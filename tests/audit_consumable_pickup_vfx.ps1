param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$Revision
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$repositoryRoot = (Resolve-Path -LiteralPath $Repository).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledDirectory).Path
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$rows = [Collections.Generic.List[object]]::new()
function Method([string]$file, [string]$name) {
    if ($file.StartsWith('src/')) {
        $sourceLines = @(& git -C $repositoryRoot show ($Revision + ':' + $file))
        if ($LASTEXITCODE -ne 0) { throw ('SOURCE_REVISION_UNREADABLE: ' + $file) }
        $source = $sourceLines -join "`n"
    } else { $source = [IO.File]::ReadAllText((Join-Path $nativeRoot $file)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count -gt 0) { throw ('SOURCE_SYNTAX_ERROR: ' + $file) }
    $methods = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name })
    if ($methods.Count -ne 1) { throw ('SOURCE_METHOD_NOT_UNIQUE: ' + $file + ':' + $name) }
    return $methods[0]
}
function Fact([string]$name, [bool]$found, [string]$file, $method, [string]$meaning) {
    $line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1
    $status = if ($found) { 'CONFIRMED' } else { 'NOT_CONFIRMED_REAUDIT' }
    $rows.Add([ordered]@{ name = $name; status = $status; file = $file; line = $line; method = $method.Identifier.ValueText; meaning = $meaning })
    Write-Output ('FACT ' + $name + ' ' + $status + ' ' + $file + ':' + $line)
}
$health = Method 'HealthPickup.cs' 'Pickup'
$healthText = $health.Body.ToString()
Fact 'native-health-selected-vfx' ($healthText.Contains('player.PlayEffectOnActor(healVFX, Vector3.zero)') -and $healthText.Contains('player.PlayEffectOnActor(armorVFX, Vector3.zero)')) 'HealthPickup.cs' $health 'The original health and armor branches call the collector actor with an actual selected VFX prefab.'
Fact 'native-mixed-health-choice' ($healthText.Contains('armorAmount > 0 && healAmount > 0f') -and $healthText.Contains('GetCurrentHealth() != player.healthHaver.GetMaxHealth()') -and $healthText.Contains('flag && healVFX != null') -and $healthText.Contains('else if (armorVFX != null)')) 'HealthPickup.cs' $health 'Mixed health/armor chooses from the pre-pickup missing-health state; an item id or mirrored health delta alone is not that event.'
Fact 'native-health-benefit-boundaries' ($healthText.Contains('if (player.IsGhost)') -and $healthText.Contains('player.HealthAndArmorSwapped') -and $healthText.Contains('player.healthHaver.ApplyHealing(healAmount)') -and $healthText.Contains('player.healthHaver.Armor += armorAmount')) 'HealthPickup.cs' $health 'The original ghost and health/armor-swap benefit branches remain native; this audit does not reimplement their rewards.'
$ammo = Method 'AmmoPickup.cs' 'Pickup'
$ammoText = $ammo.Body.ToString()
Fact 'native-ammo-success-vfx' ($ammoText.Contains('m_pickedUp = true') -and $ammoText.Contains('if (pickupVFX != null)') -and $ammoText.Contains('player.PlayEffectOnActor(pickupVFX, Vector3.zero)') -and $ammoText.IndexOf('m_pickedUp = true') -lt $ammoText.IndexOf('player.PlayEffectOnActor(pickupVFX')) 'AmmoPickup.cs' $ammo 'A real successful ammo pickup emits the authored collector VFX after its native picked-up state is set.'
$effect = Method 'GameActor.cs' 'PlayEffectOnActor'
$effectText = $effect.Body.ToString()
Fact 'native-independent-effect-spawn' ($effectText.Contains('SpawnManager.SpawnVFX(effect)') -and $effectText.Contains('gameObject.GetComponent<tk2dBaseSprite>()')) 'GameActor.cs' $effect 'The pickup effect is a separately spawned sprite, not the player body frame or a screen-space notification.'
Fact 'native-body-center-placement' ($effectText.Contains('base.sprite.WorldCenter.ToVector3ZUp()') -and $effectText.Contains('component.PlaceAtPositionByAnchor(vector + offset, tk2dBaseSprite.Anchor.MiddleCenter)')) 'GameActor.cs' $effect 'Default pickup placement uses the source body world center and the original middle-center anchor.'
Fact 'native-effect-attachment' ($effectText.Contains('gameObject.transform.parent = base.transform') -and $effectText.Contains('component.HeightOffGround = 0.2f') -and $effectText.Contains('base.sprite.AttachRenderer(component)')) 'GameActor.cs' $effect 'The spawned VFX follows its actual collector actor through the original renderer attachment.'
$killerStart = Method 'SpriteAnimatorKiller.cs' 'Start'
Fact 'native-animation-completion-subscription' ($killerStart.Body.ToString().Contains('animator != null') -and $killerStart.Body.ToString().Contains('AnimationCompleted') -and $killerStart.Body.ToString().Contains('OnAnimationCompleted')) 'SpriteAnimatorKiller.cs' $killerStart 'The prefab killer subscribes to its own animator completion; this does not establish a runtime duration.'
$killerCompleted = Method 'SpriteAnimatorKiller.cs' 'OnAnimationCompleted'
$killerBegin = Method 'SpriteAnimatorKiller.cs' 'BeginDeath'
$killerFinish = Method 'SpriteAnimatorKiller.cs' 'FinishDeath'
Fact 'native-animation-retirement-chain' ($killerCompleted.Body.ToString().Contains('BeginDeath()') -and $killerBegin.Body.ToString().Contains('FinishDeath()') -and $killerFinish.Body.ToString().Contains('SpawnManager.Despawn(base.gameObject)')) 'SpriteAnimatorKiller.cs' $killerFinish 'Original animation completion reaches the original despawn path; actual asset delays are separately inspected.'
$install = Method 'src/EtgMultiplayerPickups.cs' 'InstallPickupHooks'
$installText = $install.Body.ToString()
Fact 'existing-concrete-pickup-hooks' ($installText.Contains('typeof(HealthPickup).IsAssignableFrom(type)') -and $installText.Contains('typeof(AmmoPickup).IsAssignableFrom(type)') -and $installText.Contains('hooks.GetMethod("EquipmentPickupPrefix")')) 'src/EtgMultiplayerPickups.cs' $install 'Concrete health and ammo Pickup methods already participate in the reliable pickup arbitration.'
$acquire = Method 'src/EtgMultiplayerWorldLoot.cs' 'TryAcquireWorldConsumable'
Fact 'existing-winner-native-pickup' ($acquire.Body.ToString().Contains('pickup.Pickup(player)') -and $acquire.Body.ToString().Contains('applyingPickupGrant = true') -and $acquire.Body.ToString().Contains('return ammo == null || ammo.pickedUp')) 'src/EtgMultiplayerWorldLoot.cs' $acquire 'The local winner runs a real native Pickup, including its selected VFX; the collector view is not absent.'
$filter = Method 'src/EtgMultiplayerPickups.cs' 'FilterEquipmentPickup'
Fact 'existing-host-winner-native-route' ($filter.Body.ToString().Contains('if (!IsClient)') -and $filter.Body.ToString().Contains('TryAcquireSharedPickup(entry.state, pickup, player)') -and $filter.Body.ToString().Contains('CommitHostPickup(entry, 0)')) 'src/EtgMultiplayerPickups.cs' $filter 'The host collector uses the same native acquisition route before committing the world removal.'
$finish = Method 'src/EtgMultiplayerPickups.cs' 'FinishClientPickupOutcome'
$winnerScopes = @($finish.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'mine' })
if ($winnerScopes.Count -ne 1 -or $null -eq $winnerScopes[0].Else) { throw 'WINNER_BRANCH_NOT_UNIQUE' }
$winnerText = $winnerScopes[0].Statement.ToString()
$observerText = $winnerScopes[0].Else.Statement.ToString()
Fact 'existing-client-winner-native-route' ($winnerText.Contains('TryAcquireSharedPickup(outcome.state, outcome.localPickup, GameManager.Instance.PrimaryPlayer)')) 'src/EtgMultiplayerPickups.cs' $finish 'Only the local winner branch acquires the actual consumable through the native player.'
Fact 'observer-branch-retires-ground-only' ($observerText.Contains('ApplySpreadAmmoToTeammate(outcome.state, outcome.slot)') -and $observerText.Contains('DestroyGroundPickup(outcome.localPickup, "claim-lost")') -and -not $observerText.Contains('TryAcquireSharedPickup') -and -not $observerText.Contains('PlayEffectOnActor') -and -not $observerText.Contains('SpawnVFX')) 'src/EtgMultiplayerPickups.cs' $finish 'This exact non-winner branch removes ground objects and applies the existing teammate bonus without a local pickup VFX producer.'
$commit = Method 'src/EtgMultiplayerPickups.cs' 'CommitHostPickup'
$commitText = $commit.Body.ToString()
Fact 'host-remote-winner-is-outcome-only' ($commitText.Contains('UnregisterPickup(entry, slot == 0)') -and $commitText.Contains('BroadcastRunPacket(outcome.packet)') -and $commitText.Contains('ApplySpreadAmmoToTeammate(entry.state, slot)') -and -not $commitText.Contains('TryAcquireSharedPickup') -and -not $commitText.Contains('PlayEffectOnActor') -and -not $commitText.Contains('SpawnVFX')) 'src/EtgMultiplayerPickups.cs' $commit 'The current host remote-winner commit has no direct collector VFX call; callees and other consumers require independent inspection.'
$state = Method 'src/EtgMultiplayerPickupState.cs' 'CapturePickupStateCore'
$stateText = $state.Body.ToString()
Fact 'consumable-state-is-benefit-not-effect' ($stateText.Contains('state.timeCooldown = health != null ? health.healAmount : 0f') -and $stateText.Contains('state.roomCooldown = health != null ? health.armorAmount : 0') -and $stateText.Contains('state.uses = ammo != null ? (int)ammo.mode : 0') -and -not $stateText.Contains('healVFX') -and -not $stateText.Contains('armorVFX') -and -not $stateText.Contains('pickupVFX')) 'src/EtgMultiplayerPickupState.cs' $state 'The existing kind-4 state records benefits and mode, not the actual selected collector VFX event.'
$ghost = Method 'src/EtgMultiplayerMod.cs' 'MakeGhost'
Fact 'ghost-has-no-native-actor-producer' ($ghost.Body.ToString().Contains('mb is tk2dBaseSprite || mb is tk2dSpriteAnimator') -and $ghost.Body.ToString().Contains('UnityEngine.Object.Destroy(mb)')) 'src/EtgMultiplayerMod.cs' $ghost 'The remote visual keeps its sprite stack, not a real GameActor Pickup path; stripping alone is not a global absence proof.'
$gunCapture = Method 'src/EtgMultiplayerWeapons.cs' 'CaptureGunVfxSpawned'
Fact 'existing-gun-spawn-hook-is-scoped' ($gunCapture.Body.ToString().Contains('GunVfxSpawnScope scope = gunVfxSpawnScope') -and $gunCapture.Body.ToString().Contains('GunVfxPoolHasPrefab(scope.pool, prefab)')) 'src/EtgMultiplayerWeapons.cs' $gunCapture 'This gun VFX capture requires its own scope and pool prefab; it is not a general collector-effect consumer. Other SpawnVFX patches need separate inspection.'
$notConfirmed = @($rows | Where-Object { $_.status -ne 'CONFIRMED' })
[ordered]@{
    issue = 572
    revision = $Revision
    status = $(if ($notConfirmed.Count -eq 0) { 'SOURCE_CHAIN_CONFIRMED_NOT_PRODUCT_FIXED' } else { 'SOURCE_CHANGED_REAUDIT_REQUIRED' })
    facts = $rows.ToArray()
    productFixed = $false
    compilerInvoked = $false
    clrProductExecuted = $false
    nativeExecuted = $false
    windowUsed = $false
    limits = @('Static method-body syntax inspection only; no native game methods, Harmony installation, transport or rendering executed.', 'Actual pickup and VFX resources, selected native branches and other consumers require independent inspection; this script does not load assets.', 'Fact confirmation is not a global source-absence proof, behavioral red/green test, product repair or acceptance checkbox.', 'Runtime event delivery, actual position, animation phase, pixel visibility and retirement remain unverified.')
} | ConvertTo-Json -Depth 8
if ($notConfirmed.Count -gt 0) { throw 'STATIC_SOURCE_FACTS_NOT_CONFIRMED_REAUDIT_REQUIRED' }
