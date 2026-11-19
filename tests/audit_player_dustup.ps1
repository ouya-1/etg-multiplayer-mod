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
$playerUpdate = Method 'PlayerController.cs' 'Update'
$playerText = $playerUpdate.Body.ToString()
Fact 'native-player-calls-actor-update' ($playerText.Contains('base.Update();')) 'PlayerController.cs' $playerUpdate 'The normal player Update reaches GameActor.Update; resource names alone do not establish this producer.'
$actorUpdate = Method 'GameActor.cs' 'Update'
$dustScopes = @($actorUpdate.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('DoDustUps') })
if ($dustScopes.Count -ne 1) { throw 'NATIVE_DUSTUP_SCOPE_NOT_UNIQUE' }
$dustText = $dustScopes[0].ToString()
Fact 'native-dustup-loading-boundary' ($dustScopes[0].Condition.ToString().Contains('DoDustUps && !GameManager.Instance.IsLoadingLevel') -and $dustScopes[0].Condition.ToString().Contains('base.specRigidbody')) 'GameActor.cs' $actorUpdate 'The original dust-up scope requires the authored enable bit, a loaded level and a real rigidbody.'
Fact 'native-primary-bottom-anchor' ($dustText.Contains('base.specRigidbody.PrimaryPixelCollider.UnitBottomCenter')) 'GameActor.cs' $actorUpdate 'Run dust uses the real PrimaryPixelCollider bottom center, not the hitbox or transform origin.'
Fact 'native-run-movement-qualification' ($dustText.Contains('base.specRigidbody.Velocity.magnitude > 0f && !m_isFalling && !IsFlying') -and $dustText.Contains('base.spriteAnimator.QueryGroundedFrame()') -and $dustText.Contains('GameManager.Instance.Dungeon.CellIsPit(base.specRigidbody.UnitCenter)') -and $dustText.Contains('((PlayerController)this).IsVisible') -and $dustText.Contains('cellFloorType != CellVisualData.CellFloorType.Ice')) 'GameActor.cs' $actorUpdate 'Real motion, grounded state, visibility and the original flying, falling, pit and ice rules select the run producer.'
Fact 'native-authored-run-interval' ($dustText.Contains('m_dustUpTimer += BraveTime.DeltaTime') -and $dustText.Contains('m_dustUpTimer >= DustUpInterval / DustUpMultiplier') -and $dustText.Contains('m_dustUpTimer = 0f')) 'GameActor.cs' $actorUpdate 'The source actor owns the original elapsed timer and speed-dependent dust interval.'
Fact 'native-dry-ground-run-spawn' ($dustText.Contains('SpawnManager.SpawnVFX(dungeonDustups.runDustup, unitBottomCenter, Quaternion.identity)')) 'GameActor.cs' $actorUpdate 'Ordinary floor motion spawns a separate runDustup object at the source bottom center.'
Fact 'native-water-source-selection' ($dustText.Contains('m_currentGoopFrozen') -and $dustText.Contains('m_currentGoop.usesWaterVfx') -and $dustText.Contains('value = m_currentGoop.baseColor32') -and $dustText.Contains('SpawnManager.SpawnVFX(dungeonDustups.waterDustup, unitBottomCenter, Quaternion.identity)') -and $dustText.Contains('component.material.SetColor(m_overrideColorID, value)')) 'GameActor.cs' $actorUpdate 'The source selects water splash and color from its own original floor and goop state.'
Fact 'native-water-extra-ripple' ($dustText.Contains('if (dungeonDustups.additionalWaterDustup != null)') -and $dustText.Contains('SpawnManager.SpawnVFX(dungeonDustups.additionalWaterDustup, unitBottomCenter, Quaternion.identity, ignoresPools: true)')) 'GameActor.cs' $actorUpdate 'Water footsteps can also create the original independent ripple object.'
Fact 'native-cheese-web-table-branches' ($dustText.Contains('m_currentGoop.AppliesCheese') -and $dustText.Contains('SpeedModifierEffect.effectIdentifier.StartsWith("phase web"') -and $dustText.Contains('sharedSettingsPrefab.additionalCheeseDustup') -and $dustText.Contains('sharedSettingsPrefab.additionalWebDustup') -and $dustText.Contains('playerController.IsSlidingOverSurface') -and $dustText.Contains('sharedSettingsPrefab.additionalTableDustup')) 'GameActor.cs' $actorUpdate 'The original cheese, web and table branches are not replaceable by a guessed dry-floor timer.'
Fact 'native-landing-grounded-edge' ($playerText.Contains('QueryGroundedFrame() && !IsFlying') -and $playerText.Contains('if (!m_cachedGrounded && flag2 && !m_isFalling && IsVisible)') -and $playerText.Contains('dungeonDustups.InstantiateLandDustup(base.specRigidbody.UnitCenter)') -and $playerText.Contains('m_cachedGrounded = flag2')) 'PlayerController.cs' $playerUpdate 'Land dust follows the real grounded transition and source UnitCenter, not a received clip change.'
$roll = Method 'PlayerController.cs' 'PlayDodgeRollAnimation'
$rollText = $roll.Body.ToString()
Fact 'native-roll-visible-source' ($rollText.Contains('direction.Normalize()') -and $rollText.Contains('if (m_dodgeRollState != 0)') -and $rollText.Contains('if (IsVisible)') -and $rollText.Contains('Vector2 velocity = new Vector2(direction.x, direction.y)') -and $rollText.Contains('Mathf.Abs(velocity.x) < 0.01f') -and $rollText.Contains('Mathf.Abs(velocity.y) < 0.01f')) 'PlayerController.cs' $roll 'Roll dust has an actual source direction and visibility qualification, separate from the body clip.'
Fact 'native-custom-roll-precedence' ($rollText.Contains('if (CustomDodgeRollEffect != null)') -and $rollText.Contains('SpawnManager.SpawnVFX(CustomDodgeRollEffect, SpriteBottomCenter, Quaternion.identity)') -and $rollText.Contains('dungeonDustups.InstantiateDodgeDustup(velocity, SpriteBottomCenter)') -and $rollText.IndexOf('CustomDodgeRollEffect != null') -lt $rollText.IndexOf('InstantiateDodgeDustup(')) 'PlayerController.cs' $roll 'The authored custom roll effect takes precedence over generic directional dust at SpriteBottomCenter.'
$rollDust = Method 'DustUpVFX.cs' 'InstantiateDodgeDustup'
$sections = @($rollDust.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] })
$directions = @($sections | ForEach-Object { $_.Labels[0].Value.ToString() })
$expectedDirections = @('NORTH', 'NORTHEAST', 'EAST', 'SOUTHEAST', 'SOUTH', 'SOUTHWEST', 'WEST', 'NORTHWEST')
$missingDirections = @($expectedDirections | Where-Object { ('DungeonData.Direction.' + $_) -notin $directions })
Fact 'native-eight-roll-directions' ($sections.Count -eq 8 -and $missingDirections.Count -eq 0 -and $rollDust.Body.ToString().Contains('DungeonData.GetDirectionFromVector2(velocity)')) 'DustUpVFX.cs' $rollDust 'The generic roll producer selects the original eight direction branches.'
$northText = ($sections | Where-Object { $_.Labels[0].Value.ToString() -eq 'DungeonData.Direction.NORTH' }).ToString()
$eastText = ($sections | Where-Object { $_.Labels[0].Value.ToString() -eq 'DungeonData.Direction.EAST' }).ToString()
Fact 'native-authored-roll-mirrors' ($northText.Contains('if (rollNorthDustup != null)') -and $northText.Contains('SpawnManager.SpawnVFX(rollSouthDustup, worldPosition, Quaternion.identity)') -and $northText.Contains('.FlipY = true') -and $eastText.Contains('if (rollEastDustup != null)') -and $eastText.Contains('SpawnManager.SpawnVFX(rollWestDustup, worldPosition, Quaternion.identity)') -and $eastText.Contains('.FlipX = true')) 'DustUpVFX.cs' $rollDust 'Missing north/east prefabs use original mirrored alternatives; prefab names are not the direction contract.'
$landDust = Method 'DustUpVFX.cs' 'InstantiateLandDustup'
Fact 'native-land-object-spawn' ($landDust.Body.ToString().Contains('SpawnManager.SpawnVFX(rollLandDustup, worldPosition, Quaternion.identity)')) 'DustUpVFX.cs' $landDust 'The grounded edge spawns the original distinct rollLandDustup object.'
$animationEvent = Method 'PlayerController.cs' 'HandleAnimationEvent'
$animationText = $animationEvent.Body.ToString()
Fact 'native-player-frame-handler-audio' ($animationText.Contains('animationAudioEvents[i].eventTag == frame.eventInfo') -and $animationText.Contains('AkSoundEngine.PostEvent(') -and -not $animationText.Contains('SpawnVFX') -and -not $animationText.Contains('DustUp')) 'PlayerController.cs' $animationEvent 'Player eventInfo footsteps reach audio, not the three dedicated dust-up producers.'
$ghost = Method 'src/EtgMultiplayerMod.cs' 'MakeGhost'
$ghostText = $ghost.Body.ToString()
Fact 'ghost-strips-original-actor-logic' ($ghostText.Contains('c.name == "PlayerSprite" || c.name == "shadow" || c.name == "Shadow"') -and $ghostText.Contains('UnityEngine.Object.Destroy(c.gameObject)') -and $ghostText.Contains('mb is tk2dBaseSprite || mb is tk2dSpriteAnimator') -and $ghostText.Contains('UnityEngine.Object.Destroy(mb)')) 'src/EtgMultiplayerMod.cs' $ghost 'The remote body keeps the visual stack but does not retain GameActor/PlayerController Update logic.'
$drive = Method 'src/EtgMultiplayerMod.cs' 'DriveGhostAnimation'
$driveText = $drive.Body.ToString()
Fact 'ghost-driver-is-body-sampling' ($driveText.Contains('tk2dSpriteAnimationClip[] clips = anim.Library.clips') -and $driveText.Contains('anim.Play(c, startTime, 0f)') -and $driveText.Contains('anim.SetFrame(Mathf.Clamp((int)p.presFrame, 0, c.frames.Length - 1), false)') -and -not $driveText.Contains('DustUp') -and -not $driveText.Contains('PlayDodgeRollAnimation')) 'src/EtgMultiplayerMod.cs' $drive 'Replaying a body clip/frame does not run the original dust-up or grounded-edge producers.'
$pose = Method 'src/EtgMultiplayerMod.cs' 'BuildPlayerStatePacket'
$poseText = $pose.Body.ToString()
Fact 'pose-base-is-not-dust-event' ($poseText.Contains('pkt[7] = clipIdx') -and $poseText.Contains('pkt[20] = frameIdx') -and $poseText.Contains('ProjectileWire.WriteSingle(pkt, 8, pos.x)') -and $poseText.Contains('ProjectileWire.WriteSingle(pkt, 12, pos.y)') -and $poseText.Contains('ProjectileWire.WriteSingle(pkt, 16, pos.z)') -and -not $poseText.Contains('DustUp') -and -not $poseText.Contains('m_cachedGrounded') -and -not $poseText.Contains('m_dustUpTimer')) 'src/EtgMultiplayerMod.cs' $pose 'The base pose writer carries visual samples, not an original dust event; this alone is not a complete wire-absence proof.'
$footprint = Method 'src/EtgMultiplayerRoomAdmission.cs' 'SampleRoomFootprint'
$footprintText = $footprint.Body.ToString()
Fact 'existing-footprint-is-spatial' ($footprintText.Contains('player.specRigidbody.PrimaryPixelCollider') -and $footprintText.Contains('min = collider.LowerLeft, max = collider.UpperRight') -and -not $footprintText.Contains('DustUp') -and -not $footprintText.Contains('m_cachedGrounded')) 'src/EtgMultiplayerRoomAdmission.cs' $footprint 'Existing inclusive primary corners provide spatial data, not the original timer or grounded event.'
$enemyVfx = Method 'src/EtgMultiplayerEnemyVfx.cs' 'EnemyVfxClassify'
Fact 'enemy-vfx-is-ai-actor-owned' ($enemyVfx.Body.ToString().Contains('owner = animator.aiActor') -and $enemyVfx.Body.ToString().Contains('EnemyIdForActor(owner)')) 'src/EtgMultiplayerEnemyVfx.cs' $enemyVfx 'The named enemy VFX classification uses AIActor identity rather than the remote player source slot.'
$notConfirmed = @($rows | Where-Object { $_.status -ne 'CONFIRMED' })
[ordered]@{
    issue = 565
    revision = $Revision
    status = $(if ($notConfirmed.Count -eq 0) { 'SOURCE_CHAIN_CONFIRMED_NOT_PRODUCT_FIXED' } else { 'SOURCE_CHANGED_REAUDIT_REQUIRED' })
    facts = $rows.ToArray()
    productFixed = $false
    compilerInvoked = $false
    clrProductExecuted = $false
    nativeExecuted = $false
    windowUsed = $false
    limits = @('Static source inspection only; no game method bodies, Harmony installation, transport, movement, collisions or rendering executed.', 'The real floor/character/VFX resources and body animation events require independent read-only inspection; this script does not load assets.', 'Fact confirmation is not a global source-absence proof, product repair, red/green behavior test or acceptance checkbox.', 'All real room instances, event timing, position, direction, pixel visibility and retirement remain unverified.')
} | ConvertTo-Json -Depth 8
if ($notConfirmed.Count -gt 0) { throw 'STATIC_SOURCE_FACTS_NOT_CONFIRMED_REAUDIT_REQUIRED' }
