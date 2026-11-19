$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\dagger-reticles-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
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
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs -Force
$generated = [Collections.Generic.List[string]]::new()
try {
$names = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
    'EtgMultiplayerDaggerReticleWire.cs', 'EtgMultiplayerDaggerReticles.cs', 'EtgMultiplayerReplaySpriteMesh.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs')
$paths = @($names | ForEach-Object { Join-Path $project "src\$_" }) + @(
    (Join-Path $PSScriptRoot 'EnemyLaserRuntimeTests.cs'), (Join-Path $PSScriptRoot 'DaggerReticleTests.cs'), $PSCommandPath)
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $path)
    $generated.Add($snapshot)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source=$path; snapshot=$snapshot }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$shared = [IO.File]::ReadAllText((Join-Path $inputs 'EnemyLaserRuntimeTests.cs'))
$marker = 'namespace EtgMultiplayer'
if ($shared.IndexOf($marker) -lt 0) { throw 'Shared engine fixture marker absent' }
$engineStubs = Join-Path $inputs 'EngineStubs.generated.cs'
$generated.Add($engineStubs)
[IO.File]::WriteAllText($engineStubs, $shared.Substring(0, $shared.IndexOf($marker)))
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Invoke-Suite([string]$label, [string]$replaceName = '', [string]$replacePath = '') {
    $sources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
        'EtgMultiplayerDaggerReticleWire.cs', 'EtgMultiplayerDaggerReticles.cs', 'EtgMultiplayerReplaySpriteMesh.cs', 'EngineStubs.generated.cs', 'DaggerReticleTests.cs') |
        ForEach-Object { if ($_ -eq $replaceName) { $replacePath } else { Join-Path $inputs $_ } }
    $exe = Join-Path $run "$label.exe"
    $generated.Add($exe)
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @sources 2>&1 |
        Tee-Object -FilePath (Join-Path $run "$label-compile.log") | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Dagger compilation failed, not a caught mutation: $label" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$label.log") -Encoding utf8
    if (@($output | Where-Object { $_ -match '^Dagger reticles: \d+ checks, \d+ failures\.$' }).Count -ne 1) {
        throw "Dagger suite did not execute to completion: $label"
    }
    [pscustomobject]@{ exit=$code; output=$output }
}
$result = Invoke-Suite 'baseline'
$result.output | Write-Output
if ($result.exit -ne 0) { throw "Dagger regression failed: $run" }
$mutations = @(
    @{Name='unconditional-native-rebuild'; File='EtgMultiplayerDaggerReticles.cs';
      Before='ReplaySpriteMesh.For(view.meshes, line.Id).Apply(sprite, (line.Flags & 4) != 0);';
      After='sprite.IsPerpendicular = (line.Flags & 4) != 0; sprite.ForceRotationRebuild();';
      Expected='FAIL dagger unchanged geometry across 300 snapshots does not rebuild'},
    @{Name='orientation-only'; File='EtgMultiplayerDaggerReticles.cs';
      Before='ReplaySpriteMesh.For(view.meshes, line.Id).Apply(sprite, (line.Flags & 4) != 0);';
      After='if (sprite.IsPerpendicular != ((line.Flags & 4) != 0)) sprite.IsPerpendicular = (line.Flags & 4) != 0;';
      Expected='FAIL dagger rotation rebuilds geometry once'},
    @{Name='duplicate-rotation-rebuild'; File='EtgMultiplayerDaggerReticles.cs';
      Before='ReplaySpriteMesh.For(view.meshes, line.Id).Apply(sprite, (line.Flags & 4) != 0);';
      After='ReplaySpriteMesh.For(view.meshes, line.Id).Apply(sprite, (line.Flags & 4) != 0); sprite.ForceRotationRebuild();';
      Expected='FAIL dagger rotation rebuilds geometry once'},
    @{Name='retain-line-mesh'; File='EtgMultiplayerDaggerReticles.cs'; Before='view.meshes.Remove(line);'; After='';
      Expected='FAIL dagger removed line releases mesh cache'},
    @{Name='retain-view-mesh'; File='EtgMultiplayerDaggerReticles.cs'; Before='view.meshes.Clear();'; After='';
      Expected='FAIL dagger view retirement releases mesh caches'},
    @{Name='cleanup-observed-too-late'; File='EtgMultiplayerDaggerReticles.cs'; Before='AccessTools.Method(type, "CleanupReticles")'; After='AccessTools.Method(type, "OnForceEnded")'; Expected='FAIL cleanup edge observed before native quick dagger fire'},
    @{Name='unchanged-frame-rebuilt'; File='EtgMultiplayerDaggerReticles.cs'; Before='if (view.sequence == frame.Sequence)'; After='if (false)'; Expected='FAIL unchanged frame avoids geometry writes'},
    @{Name='duplicate-refresh'; File='EtgMultiplayerDaggerReticleWire.cs'; Before='frame.Sequence - prior.Frame.Sequence)) <= 0'; After='frame.Sequence - prior.Frame.Sequence)) < 0'; Expected='FAIL duplicate does not refresh lifetime'},
    @{Name='stale-sticky'; File='EtgMultiplayerDaggerReticleWire.cs'; Before=' && now - at <= StaleAfter'; After=''; Expected='FAIL lost end expires'},
    @{Name='duplicate-line'; File='EtgMultiplayerDaggerReticleWire.cs'; Before=' || !ids.Add(line.Id)'; After=''; Expected='FAIL duplicate line identity rejected'},
    @{Name='old-revision'; File='EtgMultiplayerDaggerReticleWire.cs'; Before=' || data[7] != revision'; After=''; Expected='FAIL header field rejected 7'},
    @{Name='wire-tombstone'; File='EtgMultiplayerDaggerReticleWire.cs'; Before=' || tombstoned'; After=''; Expected='FAIL tombstone never stored'},
    @{Name='host-client-emits'; File='EtgMultiplayerDaggerReticles.cs'; Before='if (IsClient || !hosting || !sessionStarted || id < 0'; After='if (!hosting || !sessionStarted || id < 0'; Expected='FAIL client cannot capture host reticles'},
    @{Name='native-hidden'; File='EtgMultiplayerDaggerReticles.cs'; Before='|| !sprite.renderer.enabled || sprite.Collection == null'; After='|| sprite.Collection == null'; Expected='FAIL hidden native line omitted'},
    @{Name='cleanup-removes-shrinking'; File='EtgMultiplayerDaggerReticles.cs'; Before='IEnumerable list = field.GetValue(script) as IEnumerable;'; After='IEnumerable list = field.GetValue(script) as IEnumerable; owner.sources.Clear();'; Expected='FAIL cleanup retains actual shrinking knife sprites'},
    @{Name='native-owner-death'; File='EtgMultiplayerDaggerReticles.cs'; Before='if (!alive || sprite == null'; After='if (sprite == null'; Expected='FAIL dead owner cannot keep reticles'},
    @{Name='stored-tombstone'; File='EtgMultiplayerDaggerReticles.cs'; Before='!IsEnemyTombstoned(pair.Key) && '; After=''; Expected='FAIL tombstone suppresses already stored frame'},
    @{Name='old-floor-render'; File='EtgMultiplayerDaggerReticles.cs'; Before=' && state.floor == myFloor'; After=''; Expected='FAIL old floor cannot draw'},
    @{Name='hidden-owner'; File='EtgMultiplayerDaggerReticles.cs'; Before='&& state.visible && state.actor != null'; After='&& state.actor != null'; Expected='FAIL invisible owner cannot draw'},
    @{Name='client-controller'; File='EtgMultiplayerDaggerReticles.cs'; Before='go.layer = template.source.gameObject.layer;'; After='go.AddComponent<LineReticleController>(); go.layer = template.source.gameObject.layer;'; Expected='FAIL client view contains no native controller damage or collider'},
    @{Name='client-collider'; File='EtgMultiplayerDaggerReticles.cs'; Before='sprite.CreateBoxCollider = false;'; After='sprite.CreateBoxCollider = true;'; Expected='FAIL client view contains no native controller damage or collider'},
    @{Name='anchor-before-collection'; File='EtgMultiplayerDaggerReticles.cs'; Before='sprite.SetSprite(template.collections[line.Collection], line.Sprite);'; After='/* intentionally omitted */'; Count=2; Expected='FAIL collection initialized before anchor geometry'},
    @{Name='frozen-parent'; File='EtgMultiplayerDaggerReticles.cs'; Before='sprite.anchor = template.source.anchor;'; After='sprite.transform.parent = actor.transform; sprite.anchor = template.source.anchor;'; Expected='FAIL reticle independent from frozen actor subtree'}
)
$negativeResults = foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText((Join-Path $inputs $mutation.File))
    $expectedCount = if ($mutation.ContainsKey('Count')) { $mutation.Count } else { 1 }
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne $expectedCount) { throw "Mutation target count: $($mutation.Name)" }
    $path = Join-Path $run ($mutation.Name + '.cs')
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $original.Replace($mutation.Before, $mutation.After))
    $negative = Invoke-Suite $mutation.Name $mutation.File $path
    if ($negative.exit -eq 0 -or $negative.output -notcontains $mutation.Expected) { throw "Mutation not caught: $($mutation.Name)" }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; expected=$mutation.Expected; caught=$true}
}
$main = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerTransportPolicy.cs'))
$wiring = @(
    $main.Contains('InstallDaggerReticleHooks(h);'),
    $main.Contains('TickDaggerReticles(dt);'),
    $main.Contains('ClearDaggerReticles();'),
    $main.Contains('DropDaggerReticles(id);'),
    $main.Contains('else if (type == DaggerReticleWire.Message) { if (IsClient) HandleDaggerReticles(data); }'),
    [regex]::IsMatch($main, 'case DaggerReticleWire.Message:\s*return DaggerReticleWire.Valid\(data, ProtocolRevision\);'),
    $world.Contains('|| type == DaggerReticleWire.Message'),
    $policy.Contains('Row(0xB1, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgDaggerReticle")'),
    [regex]::IsMatch($main, 'return type == MsgPlayerState \|\| type == MsgEnemySnap \|\| type == MsgProjectileSnapshot[\s\S]{0,500}\|\| type == DaggerReticleWire.Message')
)
if (@($wiring | Where-Object { -not $_ }).Count) { throw 'Dagger feature disconnected from runtime' }
[pscustomobject]@{pass=$true; baseline=$result.output; wiringChecks=$wiring.Count; mutations=@($negativeResults);
    nativeUnityExecution=$false; note='Full production source with engine stand-ins; not actual multiplayer timing or visual acceptance.'} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "DAGGER-RETICLES PASS: $run"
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
            ($file.DirectoryName -ine $run -and $file.DirectoryName -ine $inputs)) { throw 'Generated cleanup target changed.' }
        Remove-Item -LiteralPath $path -Force
    }
    [pscustomobject]@{ status='CLEANED'; scope='This invocation copied/generated source and executables';
        retained='Source paths, result and compile/runtime logs including rejected mutations'; localTouched=$false } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'cleanup-result.json') -Encoding utf8
}
