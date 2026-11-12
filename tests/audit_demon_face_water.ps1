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
function Method([string]$file, [string]$name, [int]$parameterCount = -1) {
    if ($file.StartsWith('src/')) {
        $sourceLines = @(& git -C $repositoryRoot show ($Revision + ':' + $file))
        if ($LASTEXITCODE -ne 0) { throw ('SOURCE_REVISION_UNREADABLE: ' + $file) }
        $source = $sourceLines -join "`n"
    } else { $source = [IO.File]::ReadAllText((Join-Path $nativeRoot $file)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count -gt 0) { throw ('SOURCE_SYNTAX_ERROR: ' + $file) }
    $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name -and ($parameterCount -lt 0 -or $_.ParameterList.Parameters.Count -eq $parameterCount)
    })
    if ($methods.Count -ne 1) { throw ('SOURCE_METHOD_NOT_UNIQUE: ' + $file + ':' + $name) }
    return $methods[0]
}
function Fact([string]$name, [bool]$found, [string]$file, $method, [string]$meaning) {
    $line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1
    $rows.Add([ordered]@{ name = $name; status = $(if ($found) { 'CONFIRMED' } else { 'NOT_CONFIRMED_REAUDIT' }); file = $file; line = $line; method = $method.Identifier.ValueText; meaning = $meaning })
    Write-Output ('FACT ' + $name + ' ' + $(if ($found) { 'CONFIRMED' } else { 'NOT_CONFIRMED_REAUDIT' }) + ' ' + $file + ':' + $line)
}
$trigger = Method 'DemonFaceController.cs' 'HandleTrigger'
$triggerText = $trigger.Body.ToString()
Fact 'native-projectile-water-entry' ($triggerText.Contains('projectile.damageTypes') -and $triggerText.Contains('CoreDamageTypes.Water') -and $triggerText.Contains('HitWithWater()')) 'DemonFaceController.cs' $trigger 'Real water projectile contact enters the local DemonFace, not a shared trigger by itself.'
$water = Method 'DemonFaceController.cs' 'HitWithWater'
$waterText = $water.Body.ToString()
Fact 'native-instance-water-once' ($waterText.Contains('if (!m_hasDrunkDeeplyFromTheSweetSweetWaters)') -and $waterText.Contains('m_hasDrunkDeeplyFromTheSweetSweetWaters = true') -and $waterText.IndexOf('= true') -lt $waterText.IndexOf('ProvideDumbReward()')) 'DemonFaceController.cs' $water 'The source one-shot flag belongs to this native instance.'
$reward = Method 'DemonFaceController.cs' 'ProvideDumbReward'
$rewardText = $reward.Body.ToString()
Fact 'native-water-reward-spawn' ($rewardText.Contains('new WaitForSeconds(0.5f)') -and $rewardText.Contains('WaterRewardTable.GetSingleItemForPlayer(GameManager.Instance.PrimaryPlayer)') -and $rewardText.Contains('LootEngine.SpawnItem(')) 'DemonFaceController.cs' $reward 'The local original coroutine rolls and spawns an item after 0.5 seconds.'
$spawn = Method 'LootEngine.cs' 'SpawnInternal'
Fact 'native-gun-reward-drop' ($spawn.Body.ToString().Contains('spawnedItem.GetComponent<Gun>()') -and $spawn.Body.ToString().Contains('component.DropGun(2f)')) 'LootEngine.cs' $spawn 'A selected Gun reward enters the real DropGun observation path.'
$drop = Method 'Gun.cs' 'DropGun'
$ownedWrites = @($drop.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $_.Left.ToString().EndsWith('HasBeenPickedUp') })
Fact 'native-drop-does-not-invent-owned' ($ownedWrites.Count -eq 0) 'Gun.cs' $drop 'Dropping a newly spawned gun does not turn it into a previously acquired player drop.'
$capture = Method 'src/EtgMultiplayerPickupState.cs' 'CapturePickupStateCore'
Fact 'owned-bit-from-real-pickup' ($capture.Body.ToString().Contains('if (gun.HasBeenPickedUp) state.flags |= 1;')) 'src/EtgMultiplayerPickupState.cs' $capture 'The owned flag derives from the real Gun pickup state.'
$dropped = Method 'src/EtgMultiplayerPickups.cs' 'GunDroppedPostfix'
Fact 'gun-drop-observed' ($dropped.Body.ToString().Contains('Instance.ObserveLocalDrop(__instance, __result)')) 'src/EtgMultiplayerPickups.cs' $dropped 'The new gun is passed into the existing local-drop observer.'
$observe = Method 'src/EtgMultiplayerPickups.cs' 'ObserveLocalDrop'
Fact 'real-grounded-continuation' ($observe.Body.ToString().Contains('debris.OnGrounded += delegate { GroundedLocalDrop(instanceId, drop); }')) 'src/EtgMultiplayerPickups.cs' $observe 'The actual debris landing drives the selected product method.'
$ground = Method 'src/EtgMultiplayerPickups.cs' 'GroundedLocalDrop'
$newBranches = @($ground.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq '(state.flags & 1) == 0' })
$clientDestroy = @($newBranches | Where-Object { $_.Statement.ToString().Contains('DestroyGroundPickup(drop.pickup, "drop-escrow")') -and $_.Statement.ToString().Contains('return;') })
$hostBranch = @($ground.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq '!IsClient' })
Fact 'client-new-gun-destroy-branch' ($clientDestroy.Count -eq 1 -and $hostBranch.Count -eq 1 -and $hostBranch[0].SpanStart -lt $clientDestroy[0].SpanStart -and $hostBranch[0].Statement.ToString().Contains('return;')) 'src/EtgMultiplayerPickups.cs' $ground 'After the host branch returns, the unowned client Gun is cleared rather than announced.'
Fact 'host-new-reward-route-exists' ($ground.Body.ToString().Contains('RegisterPersonalWorldLoot(drop.pickup, state, IsPersonalBossDrop(drop.pickup, state))')) 'src/EtgMultiplayerPickups.cs' $ground 'Host-authored native rewards have an existing world-loot route; this is not all rewards missing.'
$destroy = Method 'src/EtgMultiplayerPickups.cs' 'DestroyGroundPickup' 2
Fact 'ground-object-really-retired' ($destroy.Body.ToString().Contains('root.SetActive(false)') -and $destroy.Body.ToString().Contains('UnityEngine.Object.Destroy(root)')) 'src/EtgMultiplayerPickups.cs' $destroy 'The clear path disables and destroys the actual ground root.'
$receive = Method 'src/EtgMultiplayerPickups.cs' 'HandlePickupDrop'
Fact 'existing-drop-is-owned-only' ($receive.Body.ToString().Contains('(state.flags & 1) != 0')) 'src/EtgMultiplayerPickups.cs' $receive 'The old drop request is not a safe unowned reward-source substitute.'
$sweep = Method 'src/EtgMultiplayerWorldLoot.cs' 'TickGroundLootSweep'
Fact 'ground-sweep-is-host-only' ($sweep.Body.Statements[0].ToString().Contains('IsClient') -and $sweep.Body.Statements[0].ToString().Contains('return;')) 'src/EtgMultiplayerWorldLoot.cs' $sweep 'Host scanning cannot discover a client-only spawned object.'
$lootPost = Method 'src/EtgMultiplayerWorldLoot.cs' 'WorldLootSpawnPostfix'
Fact 'spawn-postfix-is-currency-only' ($lootPost.Body.ToString().Contains('!(pickup is CurrencyPickup)')) 'src/EtgMultiplayerWorldLoot.cs' $lootPost 'The generic SpawnItem postfix does not forward this Gun water source.'
$renderer = Method 'src/EtgMultiplayerPlayerShots.cs' 'TickTeammateShot'
Fact 'teammate-shot-renders-sprite' ($renderer.Body.ToString().Contains('CreateRocketSprite(sourceSprite, "EtgmTeammateShot_"') -and $renderer.Body.ToString().Contains('collider.enabled = false')) 'src/EtgMultiplayerPlayerShots.cs' $renderer 'The received teammate shot has cosmetic rendering rather than native trigger authority.'
$sprite = Method 'src/EtgMultiplayerRocketSync.cs' 'CreateRocketSprite'
$spriteText = $sprite.Body.ToString()
Fact 'sprite-construction-no-projectile' ($spriteText.Contains('new GameObject(name)') -and $spriteText.Contains('tk2dSprite.AddComponent(') -and -not $spriteText.Contains('AddComponent<Projectile>')) 'src/EtgMultiplayerRocketSync.cs' $sprite 'The shared factory creates only a new sprite object; it does not clone a gameplay projectile.'
$notConfirmed = @($rows | Where-Object { $_.status -ne 'CONFIRMED' })
[ordered]@{
    issue = 555
    revision = $Revision
    status = $(if ($notConfirmed.Count -eq 0) { 'GAP_CONFIRMED_STATIC_NOT_FIXED' } else { 'SOURCE_CHANGED_REAUDIT_REQUIRED' })
    facts = $rows.ToArray()
    productFixed = $false
    compilerInvoked = $false
    clrProductExecuted = $false
    nativeExecuted = $false
    windowUsed = $false
    limits = @('Static source inspection only; no Harmony installation, Unity methods, collision, random roll, transport or pickup execution.', 'Requires independently verified real water projectile and normal DemonFace resource binding; this script does not load game assets.', 'Passive/active local reward behavior, beams and Black Market transfer are outside the Gun counterexample.', 'A confirmed gap is not a green product test or any acceptance checkbox.')
} | ConvertTo-Json -Depth 8
if ($notConfirmed.Count -gt 0) { throw 'STATIC_SOURCE_FACTS_NOT_CONFIRMED_REAUDIT_REQUIRED' }
