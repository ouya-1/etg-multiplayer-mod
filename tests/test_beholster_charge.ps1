$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\beholster-charge-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs -Force
$names = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
    'EtgMultiplayerBeholsterChargeWire.cs', 'EtgMultiplayerBeholsterCharge.cs', 'EtgMultiplayerMeduziMuzzle.cs',
    'EtgMultiplayerCannonbalrogEyes.cs', 'EtgMultiplayerMimicIntro.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs')
$paths = @($names | ForEach-Object { Join-Path $project "src\$_" }) + @(
    (Join-Path $PSScriptRoot 'EnemyLaserRuntimeTests.cs'), (Join-Path $PSScriptRoot 'BeholsterChargeTests.cs'),
    (Join-Path $PSScriptRoot 'MeduziMuzzleTests.cs'), (Join-Path $PSScriptRoot 'CannonbalrogEyeTests.cs'),
    (Join-Path $PSScriptRoot 'BeholsterChargeRealApi.cs'), $PSCommandPath)
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source=$path; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$shared = [IO.File]::ReadAllText((Join-Path $inputs 'EnemyLaserRuntimeTests.cs'))
$marker = 'namespace EtgMultiplayer'
if ($shared.IndexOf($marker) -lt 0) { throw 'Shared engine fixture marker absent' }
[IO.File]::WriteAllText((Join-Path $inputs 'EngineStubs.generated.cs'), $shared.Substring(0, $shared.IndexOf($marker)))
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Invoke-Suite([string]$label, [string]$replaceName = '', [string]$replacePath = '') {
    $sources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
        'EtgMultiplayerBeholsterChargeWire.cs', 'EtgMultiplayerBeholsterCharge.cs', 'EtgMultiplayerMeduziMuzzle.cs',
        'EtgMultiplayerCannonbalrogEyes.cs', 'EtgMultiplayerMimicIntro.cs', 'EngineStubs.generated.cs', 'BeholsterChargeTests.cs',
        'MeduziMuzzleTests.cs', 'CannonbalrogEyeTests.cs') |
        ForEach-Object { if ($_ -eq $replaceName) { $replacePath } else { Join-Path $inputs $_ } }
    $exe = Join-Path $run "$label.exe"
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @sources 2>&1 |
        Tee-Object -FilePath (Join-Path $run "$label-compile.log") | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Charge compilation failed, not a caught mutation: $label" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$label.log") -Encoding utf8
    $completion = @($output | Where-Object { $_ -match '^Beholster charge: \d+ checks, \d+ failures\.$' })
    if ($completion.Count -ne 1) {
        throw "Charge suite did not execute to completion: $label"
    }
    $counts = [regex]::Match($completion[0], '^Beholster charge: (\d+) checks, (\d+) failures\.$')
    if (@($output | Where-Object { $_.Contains('UNEXPECTED') }).Count) {
        throw "Charge suite raised an unexpected exception: $label"
    }
    [pscustomobject]@{ exit=$code; output=$output; checks=[int]$counts.Groups[1].Value; failures=[int]$counts.Groups[2].Value }
}
$result = Invoke-Suite 'baseline'
$result.output | Write-Output
if ($result.exit -ne 0 -or $result.failures -ne 0 -or $result.checks -lt 1) { throw "Charge regression failed: $run" }
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
$references += '-r:' + (Join-Path (Split-Path -Parent $project) 'BepInEx\core\0Harmony.dll')
$apiManifest = @($references | ForEach-Object {
    $path = $_.Substring(3)
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
})
$apiManifest | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'api-manifest.json') -Encoding utf8
$apiSources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
    'EtgMultiplayerBeholsterChargeWire.cs', 'EtgMultiplayerBeholsterCharge.cs', 'EtgMultiplayerMeduziMuzzle.cs',
    'EtgMultiplayerCannonbalrogEyes.cs', 'EtgMultiplayerMimicIntro.cs', 'BeholsterChargeRealApi.cs') | ForEach-Object { Join-Path $inputs $_ }
& $compiler -noconfig -nologo -utf8output -codepage:65001 -nostdlib+ -langversion:5 -target:library "-out:$run\real-engine-api.dll" `
    @references @apiSources 2>&1 | Tee-Object -FilePath (Join-Path $run 'real-engine-api-compile.log') | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Charge real engine API compilation failed: $run" }
Write-Output 'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
$mutations = @(
    @{Name='duplicate-refresh'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before='frame.Sequence - prior.Frame.Sequence)) <= 0'; After='frame.Sequence - prior.Frame.Sequence)) < 0'; Expected='FAIL duplicate cannot refresh lifetime'},
    @{Name='stale-sticky'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' && now - at <= StaleAfter'; After=''; Expected='FAIL lost end expires'},
    @{Name='duplicate-sprite'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' || !ids.Add(sprite.Id)'; After=''; Expected='FAIL duplicate sprite rejected'},
    @{Name='old-revision'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' || data[7] != revision'; After=''; Expected='FAIL bad header 7'},
    @{Name='tombstone-receive'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' || tombstoned'; After=''; Expected='FAIL tombstone rejected'},
    @{Name='unchanged-frame-rebuild'; File='EtgMultiplayerBeholsterCharge.cs'; Before='if (view.sequence == frame.Sequence)'; After='if (false)'; Expected='FAIL same sequence avoids geometry rebuild'},
    @{Name='skip-down-pool'; File='EtgMultiplayerBeholsterCharge.cs'; Before='DiscoverChargeSources(owner, owner.controller.chargeDownVfx, BeholsterChargeWire.Down);'; After=''; Expected='FAIL both native pools observed'},
    @{Name='ignore-native-hidden'; File='EtgMultiplayerBeholsterCharge.cs'; Before='|| !sprite.renderer.enabled || sprite.Collection == null'; After='|| sprite.Collection == null'; Expected='FAIL hidden native sprite omitted'},
    @{Name='ignore-owner-death'; File='EtgMultiplayerBeholsterCharge.cs'; Before='if (!alive || sprite == null'; After='if (sprite == null'; Expected='FAIL dead owner cannot keep charge'},
    @{Name='stored-tombstone'; File='EtgMultiplayerBeholsterCharge.cs'; Before='!IsEnemyTombstoned(pair.Key) && '; After=''; Expected='FAIL stored tombstone cannot draw'},
    @{Name='old-floor'; File='EtgMultiplayerBeholsterCharge.cs'; Before=' && state.floor == myFloor'; After=''; Expected='FAIL old floor cannot draw'},
    @{Name='hidden-owner'; File='EtgMultiplayerBeholsterCharge.cs'; Before='&& state.visible && state.actor != null'; After='&& state.actor != null'; Expected='FAIL invisible owner cannot draw'},
    @{Name='clone-animator'; File='EtgMultiplayerBeholsterCharge.cs'; Before='go.layer = template.source.gameObject.layer;'; After='go.AddComponent<tk2dSpriteAnimator>(); go.layer = template.source.gameObject.layer;'; Expected='FAIL visual has no native behavior or collision'},
    @{Name='frozen-parent'; File='EtgMultiplayerBeholsterCharge.cs'; Before='view.sprites[part.Id] = sprite;'; After='sprite.transform.parent = actor.transform; view.sprites[part.Id] = sprite;'; Expected='FAIL charge independent of frozen enemy tree'},
    @{Name='auto-collider'; File='EtgMultiplayerBeholsterCharge.cs'; Before='|| ChargeCreatesCollider(collection.spriteDefinitions[part.Frame])'; After=''; Expected='FAIL collision-bearing resource rejected before sprite creation'},
    @{Name='muzzle-kind-omitted'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' && sprite.Kind != MeduziMuzzle'; After=''; Expected='FAIL muzzle captures finalized native pose and frame'},
    @{Name='muzzle-owner-unchecked'; File='EtgMultiplayerMeduziMuzzle.cs'; Before=' || actor.EnemyGuid != MeduziMuzzleGuid'; After=''; Expected='FAIL muzzle owner admission guard 0'},
    @{Name='muzzle-pool-unchecked'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='|| !object.ReferenceEquals(MeduziMuzzlePool(actor), __instance)'; After=''; Expected='FAIL muzzle native pool identity required before owner allocation'},
    @{Name='muzzle-prefab-unchecked'; File='EtgMultiplayerMeduziMuzzle.cs'; Before=' || !object.ReferenceEquals(scope.prefab, prefab)'; After=''; Expected='FAIL muzzle wrong prefab and uninstantiated asset rejected'},
    @{Name='muzzle-asset-is-instance'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='|| object.ReferenceEquals(prefab, __result)'; After=''; Expected='FAIL muzzle wrong prefab and uninstantiated asset rejected'},
    @{Name='muzzle-duplicate-instance'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='if (source.sprite == sprites[0]) return;'; After='if (false) return;'; Expected='FAIL muzzle duplicate spawn observation deduplicated'},
    @{Name='muzzle-scope-not-restored'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='meduziMuzzleScope = __state;'; After='meduziMuzzleScope = null;'; Expected='FAIL muzzle native exception and outer scope preserved'},
    @{Name='muzzle-publish-failed-call'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='current != null && __exception == null'; After='current != null'; Expected='FAIL muzzle failed native call does not publish'},
    @{Name='muzzle-client-observes'; File='EtgMultiplayerMeduziMuzzle.cs'; Before=' || plugin.IsClient'; After=''; Expected='FAIL muzzle client cannot capture'},
    @{Name='muzzle-wrong-floor'; File='EtgMultiplayerMeduziMuzzle.cs'; Before=' || state.floor != plugin.hostFloorCounter'; After=''; Expected='FAIL muzzle owner admission guard 7'},
    @{Name='muzzle-tombstone'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='|| plugin.IsEnemyTombstoned(id)'; After=''; Expected='FAIL muzzle owner admission guard 8'},
    @{Name='muzzle-source-unbounded'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='scope.owner.sources.Count >= BeholsterChargeWire.MaxSprites'; After='false'; Expected='FAIL muzzle source capacity bounded and reported'},
    @{Name='muzzle-owner-unbounded'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='plugin.chargeOwners.Count >= BeholsterChargeWire.MaxOwners'; After='false'; Expected='FAIL muzzle owner capacity bounded'},
    @{Name='muzzle-unsupported-tree'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='sprites.Length != 1 || '; After=''; Expected='FAIL muzzle unsupported sprite tree rejected visibly'},
    @{Name='muzzle-native-tilt'; File='EtgMultiplayerBeholsterCharge.cs'; Before='? template.source.ignoresTiltworldDepth : true;'; After='? true : true;'; Expected='FAIL muzzle native frame pose tilt and independent view'},
    @{Name='muzzle-finalizer-detached'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziMuzzlePoolFinalizer")'; After='finalizer: null'; Expected='FAIL muzzle finalizer installed'},
    @{Name='muzzle-samples-too-early'; File='EtgMultiplayerMeduziMuzzle.cs'; Before='scope.sources.Add(captured);'; After='scope.sources.Add(captured); captured.pending = false; scope.plugin.SampleBeholsterCharge(scope.id, scope.owner, true);'; Expected='FAIL muzzle waits for outer native pose finalization'},
    @{Name='muzzle-stale-actor'; File='EtgMultiplayerMeduziMuzzle.cs'; Before=' || owner.actor != actor'; After=''; Expected='FAIL muzzle replacement actor does not inherit stale sources'},
    @{Name='cannon-flash-kind'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' && sprite.Kind != CannonEyeFlash'; After=''; Expected='FAIL cannon both native eye pools captured'},
    @{Name='cannon-loop-kind'; File='EtgMultiplayerBeholsterChargeWire.cs'; Before=' && sprite.Kind != CannonEyeLoop'; After=''; Expected='FAIL cannon both native eye pools captured'},
    @{Name='cannon-no-catchup'; File='EtgMultiplayerBeholsterCharge.cs'; Before='TrackCannonbalrogEyeOwners();'; After=''; Expected='FAIL cannon pre-enrollment native event catches up'},
    @{Name='cannon-skip-flash'; File='EtgMultiplayerBeholsterCharge.cs'; Before='DiscoverChargeSources(owner, owner.cannonEyeFlashPool, BeholsterChargeWire.CannonEyeFlash);'; After=''; Expected='FAIL cannon both native eye pools captured'},
    @{Name='cannon-skip-loop'; File='EtgMultiplayerBeholsterCharge.cs'; Before='DiscoverChargeSources(owner, owner.cannonEyeLoopPool, BeholsterChargeWire.CannonEyeLoop);'; After=''; Expected='FAIL cannon both native eye pools captured'},
    @{Name='cannon-ambiguous-pool'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before='if (found) return null;'; After=''; Expected='FAIL cannon ambiguous pool rejected'},
    @{Name='cannon-wrong-kind'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before='(kind == BeholsterChargeWire.CannonEyeLoop ? "shoot_vfx" : null)'; After='"shoot_vfx"'; Expected='FAIL cannon unrelated kinds rejected'},
    @{Name='cannon-owner-guid'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before='actor == null || actor.EnemyGuid != CannonbalrogEyeGuid || actor.CompanionOwner != null'; After='actor == null || actor.CompanionOwner != null'; Expected='FAIL cannon owner guard 4'},
    @{Name='cannon-owner-floor'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before='|| state.floor != hostFloorCounter'; After=''; Expected='FAIL cannon owner guard 9'},
    @{Name='cannon-owner-tombstone'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before=' || IsEnemyTombstoned(id)'; After=''; Expected='FAIL cannon owner guard 10'},
    @{Name='cannon-owner-capacity'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before='chargeOwners.Count >= BeholsterChargeWire.MaxOwners'; After='false'; Expected='FAIL cannon owner capacity bounded'},
    @{Name='cannon-owner-replaced'; File='EtgMultiplayerCannonbalrogEyes.cs'; Before=' && object.ReferenceEquals(owner.actor, actor)'; After=''; Expected='FAIL cannon replacement does not inherit old effects'}
)
$negativeResults = foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText((Join-Path $inputs $mutation.File))
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne 1) { throw "Mutation target count: $($mutation.Name)" }
    $path = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($path, $original.Replace($mutation.Before, $mutation.After))
    $negative = Invoke-Suite $mutation.Name $mutation.File $path
    if ($negative.exit -ne 1 -or $negative.checks -ne $result.checks -or $negative.failures -lt 1 -or
        $negative.output -notcontains $mutation.Expected) { throw "Mutation not caught completely: $($mutation.Name)" }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; checks=$negative.checks;
        failures=$negative.failures; exit=$negative.exit; expected=$mutation.Expected; caught=$true}
}
$main = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerTransportPolicy.cs'))
$wiring = @(
    $main.Contains('InstallBeholsterChargeHooks(h);'),
    $main.Contains('InstallMeduziMuzzleHooks(h);'),
    $main.Contains('InstallCannonbalrogEyeHooks(h);'),
    $main.Contains('TickBeholsterCharge(dt);'),
    $main.Contains('ClearBeholsterCharge();'),
    $main.Contains('DropBeholsterCharge(id);'),
    $main.Contains('else if (type == BeholsterChargeWire.Message) { if (IsClient) HandleBeholsterCharge(data); }'),
    [regex]::IsMatch($main, 'case BeholsterChargeWire.Message:\s*return BeholsterChargeWire.Valid\(data, ProtocolRevision\);'),
    $world.Contains('|| type == BeholsterChargeWire.Message'),
    $policy.Contains('Row(0xB2, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)'),
    [regex]::IsMatch($main, 'return type == MsgPlayerState \|\| type == MsgEnemySnap \|\| type == MsgProjectileSnapshot[\s\S]{0,600}\|\| type == BeholsterChargeWire.Message')
)
if (@($wiring | Where-Object { -not $_ }).Count) { throw 'Charge feature disconnected from runtime' }
foreach ($entry in $manifest) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256 -or
        (Get-FileHash -LiteralPath $entry.snapshot).Hash -ne $entry.sha256) {
        throw "Charge source changed during verification: $($entry.source)"
    }
}
foreach ($entry in $apiManifest) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) {
        throw "Charge API assembly changed during verification: $($entry.source)"
    }
}
[pscustomobject]@{pass=$true; baseline=$result.output; wiringChecks=$wiring.Count; mutations=@($negativeResults);
    realEngineApiCompile=$true; nativeUnityExecution=$false;
    note='Full production source with engine stand-ins and shipped engine API compilation; not actual multiplayer timing or visual acceptance.'} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "BEHOLSTER-CHARGE PASS: $run"
