param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$DecompiledDirectory,
    [string]$Revision = 'cb449b38788722acd4f9235df5a685ec33df3992'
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
$start = Method 'TorchController.cs' 'Start'
Fact 'native-trigger-installed' ($start.Body.ToString().Contains('OnEnterTrigger') -and $start.Body.ToString().Contains('new SpeculativeRigidbody.OnTriggerDelegate(OnEnterTrigger)')) 'TorchController.cs' $start 'The native Torch installs its real rigidbody trigger.'
$trigger = Method 'TorchController.cs' 'OnEnterTrigger'
$triggerText = $trigger.Body.ToString()
Fact 'native-real-projectile-entry' ($triggerText.Contains('if (!collisionData.OtherRigidbody.projectile)') -and $triggerText.Contains('AnyCollision(collisionData.OtherRigidbody.projectile)')) 'TorchController.cs' $trigger 'A cosmetic teammate sprite does not satisfy the native Projectile entry.'
$collision = Method 'TorchController.cs' 'AnyCollision'
$collisionText = $collision.Body.ToString()
Fact 'native-douse-qualification' ($collisionText.Contains('m_isLit &&') -and $collisionText.Contains('CoreDamageTypes.Water') -and $collisionText.Contains('anyProjectileBreaks')) 'TorchController.cs' $collision 'Dousing follows the authored water or any-projectile qualification.'
Fact 'native-lit-state-consumed' ($collisionText.Contains('m_isLit = false') -and $collisionText.IndexOf('m_isLit = false') -lt $collisionText.IndexOf('renderers[i].enabled = false')) 'TorchController.cs' $collision 'The original local state changes before its dousing presentation.'
Fact 'native-douse-renderer-and-cell' ($collisionText.Contains('renderers[i].enabled = false') -and $collisionText.Contains('base.visibilityManager.AddIgnoredRenderer(renderers[i])') -and $collisionText.Contains('Cell.cellVisualData.lightObject.SetActive(value: false)')) 'TorchController.cs' $collision 'Dousing removes the original configured renderers and the particular cell light.'
Fact 'native-douse-vfx-and-shards' ($collisionText.Contains('vFXPool.SpawnAtPosition(') -and $collisionText.Contains('if (createsShardsOnDouse)') -and $collisionText.Contains('douseShards[j].SpawnShards(')) 'TorchController.cs' $collision 'The native douse VFX and configured shard branch are distinct from generic minor breaking.'
Fact 'native-authored-flame-terminal' ($collisionText.Contains('if (disappearAfterDouse)') -and $collisionText.Contains('flameAnimator.PlayAndDestroyObject(dousedAnim)') -and $collisionText.Contains('flameAnimator.PlayAndDisableRenderer(dousedAnim)') -and $collisionText.Contains('flameAnimator.Play(dousedAnim)')) 'TorchController.cs' $collision 'Flame retirement depends on the original prefab configuration.'
Fact 'native-relight-qualification' ($collisionText.Contains('!m_isLit && canBeRelit') -and $collisionText.Contains('CoreDamageTypes.Fire') -and $collisionText.Contains('m_isLit = true')) 'TorchController.cs' $collision 'Only an already doused relightable Torch reacts to a real Fire projectile.'
Fact 'native-relight-presentation' ($collisionText.Contains('renderers[k].enabled = true') -and $collisionText.Contains('base.visibilityManager.RemoveIgnoredRenderer(renderers[k])') -and $collisionText.Contains('Cell.cellVisualData.lightObject.SetActive(value: true)') -and $collisionText.Contains('douseVfx.DestroyAll()') -and $collisionText.Contains('flameAnimator.Play(flameAnim)')) 'TorchController.cs' $collision 'Relighting restores the configured renderers, particular cell light and authored flame animation.'
$beam = Method 'TorchController.cs' 'BeamCollision'
Fact 'native-beam-is-separate' ($beam.Body.ToString().Contains('AnyCollision(p)')) 'TorchController.cs' $beam 'The real native beam has a separate entry; this bullet counterexample does not classify all remote beams.'
$lights = Method 'Dungeonator/DungeonData.cs' 'GenerateLightsForRoom'
$lightsText = $lights.Body.ToString()
Fact 'native-cell-stamp-producer' ($lightsText.Contains('GameManager.Instance.Dungeon.roomMaterialDefinitions[num5]') -and $lightsText.Contains('dungeonMaterial.lightPrefabs.SelectByWeight(out outIndex)') -and $lightsText.Contains('cellData.cellVisualData.lightObject = gameObject2') -and $lightsText.Contains('dungeonMaterial.facewallLightStamps[outIndex]') -and $lightsText.Contains('dungeonMaterial.sidewallLightStamps[outIndex]')) 'Dungeonator/DungeonData.cs' $lights 'The normal material-selected light and its corresponding wall stamps belong to the same cell.'
$decorate = Method 'TK2DInteriorDecorator.cs' 'PlaceLightDecorationForCell'
Fact 'native-stamp-torch-cell-binding' ($decorate.Body.ToString().Contains('TK2DDungeonAssembler.ApplyObjectStamp(') -and $decorate.Body.ToString().Contains('gameObject.GetComponent<TorchController>()') -and $decorate.Body.ToString().Contains('component.Cell = currentCell')) 'TK2DInteriorDecorator.cs' $decorate 'Normal wall decoration binds the real Torch to the produced cell.'
$instantiate = Method 'TK2DDungeonAssembler.cs' 'ApplyObjectStamp'
Fact 'native-real-stamp-instantiation' ($instantiate.Body.ToString().Contains('UnityEngine.Object.Instantiate(osd.objectReference)')) 'TK2DDungeonAssembler.cs' $instantiate 'The authored stamp object is actually instantiated, not only named in a table.'
$renderer = Method 'src/EtgMultiplayerPlayerShots.cs' 'TickTeammateShot'
Fact 'teammate-shot-is-cosmetic' ($renderer.Body.ToString().Contains('CreateRocketSprite(sourceSprite, "EtgmTeammateShot_"') -and $renderer.Body.ToString().Contains('collider.enabled = false')) 'src/EtgMultiplayerPlayerShots.cs' $renderer 'The received teammate bullet enters cosmetic sprite rendering rather than a Torch collision.'
$sprite = Method 'src/EtgMultiplayerRocketSync.cs' 'CreateRocketSprite'
$spriteText = $sprite.Body.ToString()
Fact 'sprite-factory-no-projectile' ($spriteText.Contains('new GameObject(name)') -and $spriteText.Contains('tk2dSprite.AddComponent(') -and -not $spriteText.Contains('Instantiate(') -and -not $spriteText.Contains('AddComponent<Projectile>') -and -not $spriteText.Contains('AddComponent<SpeculativeRigidbody>')) 'src/EtgMultiplayerRocketSync.cs' $sprite 'The shared factory creates a new sprite, not the prefab gameplay projectile or rigidbody.'
$fireplace = Method 'src/EtgMultiplayerFireplace.cs' 'ReplayFireplace'
Fact 'fireplace-replay-is-not-torch' ($fireplace.Body.ToString().Contains('fireplaceExtinguishMethod.Invoke(binding.fireplace, null)') -and -not $fireplace.Body.ToString().Contains('Torch')) 'src/EtgMultiplayerFireplace.cs' $fireplace 'Existing Fireplace replay is a different authored object and does not mutate wall Torches.'
$lighting = Method 'src/EtgMultiplayerRoomLighting.cs' 'InstallRoomLightingHooks'
Fact 'room-lighting-observes-darkroom' ($lighting.Body.ToString().Contains('HandleBecomeTerrifyingDarkRoom') -and -not $lighting.Body.ToString().Contains('Torch')) 'src/EtgMultiplayerRoomLighting.cs' $lighting 'The existing global dark-room observer is not this particular Torch cell-light contract.'
$goop = Method 'DeadlyDeadlyGoopManager.cs' 'ProcessProjectile'
Fact 'native-goop-has-no-torch-call' ($goop.Body.ToString().Contains('GoopIgnitionMode.DOUSE') -and -not $goop.Body.ToString().Contains('Torch') -and -not $goop.Body.ToString().Contains('AnyCollision')) 'DeadlyDeadlyGoopManager.cs' $goop 'Projectile goop processing does not provide an indirect Torch douse call.'
$notConfirmed = @($rows | Where-Object { $_.status -ne 'CONFIRMED' })
[ordered]@{
    issue = 560
    revision = $Revision
    status = $(if ($notConfirmed.Count -eq 0) { 'SOURCE_CHAIN_CONFIRMED_NOT_PRODUCT_FIXED' } else { 'SOURCE_CHANGED_REAUDIT_REQUIRED' })
    facts = $rows.ToArray()
    productFixed = $false
    compilerInvoked = $false
    clrProductExecuted = $false
    nativeExecuted = $false
    windowUsed = $false
    limits = @('Static source inspection only; no Harmony installation, Unity methods, transport, collision, beam or goop execution.', 'Real Castle/Gungeon material, Torch hierarchy and normal producer resource bindings must be independently inspected; this script does not load game assets.', 'Fact confirmation is not a global source-absence proof, product repair or acceptance checkbox.', 'All particular room instances, frequency, rendering, light output and lifecycle timing remain unverified.')
} | ConvertTo-Json -Depth 8
if ($notConfirmed.Count -gt 0) { throw 'STATIC_SOURCE_FACTS_NOT_CONFIRMED_REAUDIT_REQUIRED' }
