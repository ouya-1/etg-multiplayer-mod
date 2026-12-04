#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-prefix', 'missing-cooldown', 'missing-telefrag-hook', 'missing-instantiate',
        'missing-flash-hook', 'flash-transaction', 'combat-eye', 'forge-next', 'special-first',
        'metadata-route', 'metadata-flags', 'empty-half', 'cooldown-full', 'repeat-request',
        'occupied-source', 'client-escape', 'missing-native-reset-hook', 'early-telefrag', 'skip-arrival', 'skip-telefrag-delay',
        'same-room-unconfirmed', 'movement-before-position', 'missing-movement-hook', 'skip-position-observation',
        'reclaim-before-world', 'receipt-shares-arrival-deadline')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $source 'src/EtgMultiplayerActiveEffects.cs')) { $source = Join-Path $source 'src' }
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$nativeRoot = [IO.Path]::GetFullPath($DecompiledDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
$spans = [Collections.Generic.List[object]]::new()
$projections = [Collections.Generic.List[object]]::new()
function Read-Class([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path)).WithFilePath($Path)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Class missing or ambiguous: $Path $Name" }
    return $nodes[0]
}
function Read-Member($Class, [string]$Name) {
    $nodes = @($Class.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($nodes.Count -ne 1) { throw "Member missing or ambiguous: $Name count=$($nodes.Count)" }
    $location = $nodes[0].GetLocation().GetLineSpan()
    $spans.Add([ordered]@{ source = $location.Path; member = $Name; start = $nodes[0].Span.Start; length = $nodes[0].Span.Length;
        line = $location.StartLinePosition.Line + 1 })
    return $nodes[0]
}
function Remove-Nodes($Member, [object[]]$Nodes, [string]$Reason) {
    $text = $Member.ToString()
    $selected = @($Nodes | Where-Object { $null -ne $_ })
    $roots = @($selected | Where-Object {
        $candidate = $_
        @($selected | Where-Object { $_.Span.Start -lt $candidate.Span.Start -and $_.Span.End -ge $candidate.Span.End }).Count -eq 0
    } | Sort-Object { $_.Span.Start } -Descending)
    foreach ($node in $roots) {
        $text = $text.Remove($node.Span.Start - $Member.Span.Start, $node.Span.Length)
        $projections.Add([ordered]@{ member = $Member.Identifier.ValueText; reason = $Reason; removed = $node.ToString() })
    }
    return $text
}
function Project-Profile($Member) {
    $unrelated = 'ActiveProfile(?:Revive|Drill|Strike|GoopCircle|GoopLine|RadialControl|Shield|Heal|Summon|RoomObject|EscapeRope|CorpseBlast)'
    $nodes = @($Member.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -match ('^profile == ' + $unrelated + '(?:\s|$)')
    })
    return Remove-Nodes $Member $nodes 'Unrelated profile dispatch only; profile7 and common ordering retained'
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $NegativeControl $Before" }
    return $Text.Replace($Before, $After)
}
function No-Reparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$effects = Read-Class (Join-Path $source 'EtgMultiplayerActiveEffects.cs') 'EtgMultiplayerPlugin'
$prototype = Read-Class (Join-Path $source 'EtgMultiplayerTeleporterPrototype.cs') 'EtgMultiplayerPlugin'
$escape = Read-Class (Join-Path $source 'EtgMultiplayerEscapeWorld.cs') 'EtgMultiplayerPlugin'
$members = [ordered]@{}
foreach ($member in $prototype.Members) {
    $members[$member.ToString()] = $member.ToString()
    $spans.Add(@{ source = $member.GetLocation().GetLineSpan().Path; start = $member.Span.Start; length = $member.Span.Length; scope = 'complete-prototype-member' })
}
$methodNames = @('ActiveItemEscapePrefix', 'LocalOwnerForActiveItem', 'HandleActiveItemUse', 'ExecuteAuthoritativeActiveProfile',
    'HandleActiveItemUsed', 'RememberActiveItemAnswer', 'AnswerActiveItemUse', 'BuildActiveItemUsedPacket',
    'ActiveItemAnswerTable', 'RetireActiveItemAnswersForRebind', 'ClearActiveItemSlotReceipts',
    'SendActiveItemAnswerToConsumers', 'EnsureActiveItemAnswerRoom', 'ResendUnconfirmedActiveItemAnswers',
    'ActiveProfileHasSharedHalf', 'ParticipantStillHoldsSlot', 'TryPeerBySlot', 'IsActiveItemAnswerSettled',
    'HandleActiveItemAnswerConfirmation', 'MarkActiveItemRetired', 'ActiveItemRateKey', 'ActiveItemReach',
    'RejectActiveItemUse', 'ReportActiveItemUnknown', 'AnswerActiveItemDeferred', 'AnswerActiveItemIndeterminate',
    'SendActiveItemUsed', 'BuildActiveItemRequest', 'ActiveItemWireId', 'ReadActiveItem', 'SendActiveItemRequest', 'SendActiveItemReceipt',
    'SendActiveItemConsumerReceipt', 'RememberActiveItemAck', 'ActiveItemAckLookup', 'ActiveItemHealKey',
    'ApplyEscapeOnThisProcess', 'RoomName', 'HostEscapeWorldHalf', 'PendingActiveItemRequest', 'ActiveItemAnswer')
foreach ($name in $methodNames) {
    $member = Read-Member $effects $name
    $text = $member.ToString()
    if ($name -in @('HandleActiveItemUse', 'ExecuteAuthoritativeActiveProfile', 'HandleActiveItemUsed')) {
        $text = Project-Profile $member
    }
    if ($name -eq 'HandleActiveItemUsed') {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Projection {' + $text + '}')
        $projected = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })[0]
        $statements = @($projected.Body.Statements)
        $start = @($statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'profile != ActiveProfileStrike' })
        $finish = @($statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LabeledStatementSyntax] -and $_.Identifier.ValueText -eq 'applied' })
        if ($start.Count -ne 1 -or $finish.Count -ne 1) { throw 'Strike presentation projection boundary changed.' }
        $text = Remove-Nodes $projected @($statements | Where-Object { $_.Span.Start -ge $start[0].Span.Start -and $_.Span.End -le $finish[0].Span.Start }) 'Unrelated strike presentation tail only'
    }
    $members[$name] = $text
}
$shield = Read-Class (Join-Path $source 'EtgMultiplayerActiveShield.cs') 'EtgMultiplayerPlugin'
foreach ($memberName in 'ActiveItemShieldWindow','ActiveItemRequestFlagsShieldEnded','ApplyActiveItemShieldWindow','HandleActiveItemShieldEndRequest','HandleActiveItemShieldEndResult') {
    $members[$memberName] = (Read-Member $shield $memberName).ToString()
}
$managed = Read-Member $effects 'IsManagedActiveProfile'
$managedBranch = @($managed.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'profile == ActiveProfileEscape' })
if ($managedBranch.Count -ne 1) { throw 'Managed profile7 branch missing.' }
$members['IsManagedActiveProfile'] = 'private bool IsManagedActiveProfile(PlayerItem item, byte profile) {' + $managedBranch[0].ToString() + ' return false; }'
$projections.Add(@{ member = 'IsManagedActiveProfile'; reason = 'Only original profile7 branch and final false retained' })
$submissions = @($effects.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'SubmitActiveProfile' })
foreach ($member in $submissions) { $members['Submit' + $member.ParameterList.Parameters.Count] = $member.ToString() }
foreach ($member in $escape.Members) {
    $members['Escape' + $member.ToString()] = $member.ToString()
    $spans.Add(@{ source = $member.GetLocation().GetLineSpan().Path; start = $member.Span.Start; length = $member.Span.Length; scope = 'complete-escape-world-member' })
}

$installer = Read-Member $effects 'InstallActiveItemHooks'
$install = [Collections.Generic.List[string]]::new()
foreach ($statement in $installer.Body.Statements) {
    $text = $statement.ToString()
    if ($text.Contains('"DelayedRoomReset", "HandleResetAndRespawn_CR"')) {
        if ($NegativeControl -ne 'missing-native-reset-hook') { $install.Add($text.Replace('"DelayedRoomReset", "HandleResetAndRespawn_CR"', '"DelayedRoomReset"')) }
    } elseif ($text.Contains('"AfterCooldownApplied"')) {
        if ($NegativeControl -ne 'missing-cooldown') { $install.Add($text) }
    } elseif ($text.Contains('"HandleTeleportToPoint"')) {
        if ($NegativeControl -ne 'missing-movement-hook') { $install.Add($text) }
    } elseif ($text.Contains('"TelefragRandomEnemy", "TelefragRoom"')) {
        if ($NegativeControl -ne 'missing-telefrag-hook') { $install.Add($text) }
    } elseif ($text.StartsWith('MethodInfo escape =') -or $text.StartsWith('if (escape != null)')) {
        if ($NegativeControl -ne 'missing-prefix') { $install.Add($text) }
    }
}
$members['InstallTeleporterFixture'] = 'private void InstallTeleporterFixture(Harmony harmony) { int installed = 0;' + ($install -join "`n") + '}'
$projections.Add(@{ member = 'InstallActiveItemHooks'; reason = 'Original teleporter prefix/cooldown/telefrag statements; EscapeWorld only DelayedRoomReset, unrelated escape styles excluded' })

$mutations = @{
    'combat-eye' = @('&& (flags & TeleporterInCombat) == 0', '&& true')
    'forge-next' = @('tileset != GlobalDungeonData.ValidTilesets.FORGEGEON && tileset != GlobalDungeonData.ValidTilesets.HELLGEON', 'true')
    'special-first' = @('if (room.IsSecretRoom) target = room;', 'if (room.IsSecretRoom && target == null) target = room;')
    'metadata-route' = @('answer.packet[27] = pendingTeleporterResult;', 'answer.packet[27] = TeleporterRoom;')
    'empty-half' = @('if (destination != TeleporterNone) PlayRemoteTeleporterEffect(item, local);', 'if (destination == TeleporterNone) return true; PlayRemoteTeleporterEffect(item, local);')
    'cooldown-full' = @('use.DamageCooldown = __instance.CurrentDamageCooldown;', 'use.DamageCooldown = __instance.damageCooldown;')
    'repeat-request' = @('if (recorded != null)', 'if (recorded != null && false)')
    'occupied-source' = @('&& position.GetAbsoluteRoom() == room', '&& false')
    'missing-instantiate' = @('&& method.Name == "Instantiate"', '&& method.Name == "NeverInstantiate"')
    'missing-flash-hook' = @('method.Name == "FadeToColor"', 'method.Name == "NeverFadeToColor"')
    'flash-transaction' = @('profile == ActiveProfileEscape && packet[27] == TeleporterFlash', 'profile == ActiveProfileEscape && packet[27] == TeleporterFlash && false')
    'client-escape' = @('local.EscapeRoom(PlayerController.EscapeSealedRoomStyle.TELEPORTER, true, room);', 'local.TeleportToPoint(room.Cell.Value.ToCenterVector2(), true);')
    'same-room-unconfirmed' = @('&& answers.TryGetValue(ordinal, out answer) && answer.ownerAcked', '&& answers.TryGetValue(ordinal, out answer)')
    'movement-before-position' = @('use.Player = local;', 'use.Player = local; use.Moved = true;')
    'skip-position-observation' = @('if (now == to)', 'if (true)')
    'reclaim-before-world' = @('if (!pair.Value.confirmed || pair.Value.escapeWorldPending) continue;', 'if (!pair.Value.confirmed) continue;')
    'receipt-shares-arrival-deadline' = @('(arrived || Time.unscaledTime < deadline)', '(Time.unscaledTime < deadline)')
}
$productText = $members.Values -join "`n"
if ($NegativeControl -in @('early-telefrag', 'skip-arrival')) {
    $original = $members['HostEscapeWorldHalf']
    $mutated = if ($NegativeControl -eq 'early-telefrag') {
        Replace-Once $original 'float deadline = Time.unscaledTime + 6f;' 'if (onArrived != null) { onArrived(); onArrived = null; } float deadline = Time.unscaledTime + 6f;'
    } else {
        Replace-Once $original 'if (!completed) yield break;' ''
    }
    $productText = Replace-Once $productText $original $mutated
} elseif ($NegativeControl -eq 'skip-telefrag-delay') {
    $productText = Replace-Once $productText 'yield return new WaitForSeconds(1.5f);' 'yield return new WaitForSeconds(0f);'
} elseif ($NegativeControl -eq 'metadata-flags') {
    $needle = 'answer.packet[ActiveItemRequestFlagsOffset] = flags;'
    if ([regex]::Matches($members['RememberActiveItemAnswer'], [regex]::Escape($needle)).Count -ne 2) { throw 'Metadata flags shape changed.' }
    $productText = $productText.Replace($members['RememberActiveItemAnswer'], $members['RememberActiveItemAnswer'].Replace($needle, 'answer.packet[ActiveItemRequestFlagsOffset] = 0;'))
} elseif ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $productText = Replace-Once $productText $mutation[0] $mutation[1]
    if ($NegativeControl -eq 'repeat-request') {
        $productText = Replace-Once $productText 'if (activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && ordinal <= watermark' 'if (activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && false && ordinal <= watermark'
    }
}

$included = [Collections.Generic.HashSet[int]]::new()
do {
    $added = $false
    $identifiers = [Collections.Generic.HashSet[string]]::new()
    $dependencyTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Dependency {' + $productText + '}')
    foreach ($token in $dependencyTree.GetRoot().DescendantTokens()) {
        if ($token.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { [void]$identifiers.Add($token.ValueText) }
    }
    foreach ($field in @($effects.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })) {
        if ($included.Contains($field.Span.Start)) { continue }
        $used = @($field.Declaration.Variables | Where-Object { $identifiers.Contains($_.Identifier.ValueText) })
        if ($used.Count) { [void]$included.Add($field.Span.Start); $productText += "`n" + $field.ToString(); $added = $true }
    }
} while ($added)
$mod = Read-Class (Join-Path $source 'EtgMultiplayerMod.cs') 'EtgMultiplayerPlugin'
$identity = Read-Class (Join-Path $source 'EtgMultiplayerIdentity.cs') 'EtgMultiplayerPlugin'
$protocol = Read-Class (Join-Path $source 'EtgMultiplayerProtocol.cs') 'WireProtocol'
$productText += "`n" + (Read-Member $mod 'Magic').ToString() + "`n" + (Read-Member $identity 'ProtocolRevision').ToString()
$cookie = Read-Class (Join-Path $source 'EtgMultiplayerFriendshipCookie.cs') 'EtgMultiplayerPlugin'
$productText += "`n" + (Read-Member $cookie 'ActiveProfileRevive').ToString()
$imports = "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing System.Collections.ObjectModel;`nusing System.Linq;`nusing System.Reflection;`nusing System.Reflection.Emit;`nusing HarmonyLib;`nusing Dungeonator;`nusing UnityEngine;`nusing Random = UnityEngine.Random;`nusing Object = UnityEngine.Object;`n"
$generated = $imports + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $productText + "`n} public static class WireProtocol {" + (Read-Member $protocol 'Revision').ToString() + "} }`n"
$nativeMembers = [ordered]@{
    TeleporterPrototypeItem = @('ChanceToGoToNextFloor', 'ChanceToGoToEyeballRoom', 'ChanceToGoToSpecialRoom', 'ChanceToGoToBossFoyer', 'ChanceToGoToSecretFloor',
        'TelefragVFXPrefab', 'LastCooldownModifier', 'CanBeUsed', 'DoEffect', 'AfterCooldownApplied', 'HandleTelefragDelay', 'TelefragRandomEnemy', 'TelefragRoom')
    PlayerController = @('EscapeRoom', 'RespawnInPreviousRoom', 'DelayedRoomReset', 'HandleTeleportToPoint')
    PlayerItem = @('ForceApplyCooldown', 'ApplyCooldown', 'AfterCooldownApplied', 'DidDamage')
    BraveUtility = @('Shuffle')
}
foreach ($className in $nativeMembers.Keys) {
    $native = Read-Class (Join-Path $nativeRoot "$className.cs") $className
    $declaration = if ($className -eq 'BraveUtility') { 'public static class BraveUtility' } else { "public partial class $className" }
    $generated += $declaration + " {`n"
    foreach ($name in $nativeMembers[$className]) {
        $member = Read-Member $native $name
        $text = $member.ToString()
        if ($className -eq 'PlayerController' -and $name -eq 'HandleTeleportToPoint') {
            $positionWrite = @($member.Body.Statements | Where-Object { $_.ToString() -eq 'base.specRigidbody.Position = new Position(targetPoint);' })
            if ($positionWrite.Count -ne 1) { throw 'Native teleport position write changed.' }
            $movementStatements = @($member.Body.Statements | Where-Object {
                $_.Span.Start -lt $positionWrite[0].Span.Start -and $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.YieldStatementSyntax]
            }) + $positionWrite
            if ($movementStatements.Count -ne 4) { throw 'Native teleport movement waits changed.' }
            $text = 'private IEnumerator HandleTeleportToPoint(Vector2 targetPoint, GameObject departureVFXPrefab, GameObject arrivalVFX1Prefab, GameObject arrivalVFX2Prefab) {' +
                (($movementStatements | ForEach-Object { $_.ToString() }) -join "`n") + '}'
            $generated += $text + "`n"
            $projections.Add(@{ member = 'HandleTeleportToPoint'; reason = 'Three original pre-movement waits and actual rigidbody Position setter retained; UI/VFX/input tail excluded' })
            continue
        }
        $text = $text -replace '\[Header\("Synergies"\)\]\s*', ''
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            $labels = @($member.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NameColonSyntax] } | Sort-Object { $_.Span.Start } -Descending)
            foreach ($label in $labels) { $text = $text.Remove($label.Span.Start - $member.Span.Start, $label.Span.Length) }
            if ($className -eq 'PlayerController' -and $name -eq 'EscapeRoom') {
                $text = $text.Replace('targetRoom?.EnsureUpstreamLocksUnlocked();', 'if (targetRoom != null) targetRoom.EnsureUpstreamLocksUnlocked();')
            }
            $text = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + $text
        }
        $generated += $text + "`n"
    }
    $generated += "}`n"
}

Write-Output "TELEPORTER_PROTOTYPE_OUTPUT=$output"
No-Reparse $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'TeleporterPrototypeSource.cs'
$executable = Join-Path $output 'TeleporterPrototypeTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1063; negativeControl = $NegativeControl; sourceDirectory = $source; decompiledDirectory = $nativeRoot
    compileExit = $null; testExit = $null; checks = 0; failures = @(); errors = @(); cleanup = 'NOT_RUN'
    realHarmony = $true; nativeUnityExecution = $false; gameAssemblyLoaded = $false
    members = $spans; projections = $projections
    boundaries = @('Original profile7 branches plus common request/result/ACK flow are source projections; unrelated profiles removed with statements recorded.',
        'Native DoEffect/CanBeUsed/AfterCooldownApplied/ApplyCooldown/DidDamage/EscapeRoom/RespawnInPreviousRoom/DelayedRoomReset/Shuffle/telefrag bodies extracted.',
        'Actual Harmony on extracted native bodies: prefix, cooldown, telefrag Instantiate/Flash and delayed room-reset iterator.',
        'Native teleport iterator projection retains 0.1/0.4/0.1 waits and position write with real movement hook; scheduling and rigidbody Position endpoint remain controlled models.',
        'Native named argument labels removed for C#5; EscapeRoom null conditional expanded without changing branch order.',
        'Unity objects, timing scheduler, resource lookup, enemy damage, transport delivery, TryCoopPosition are controlled stubs.',
        'Eye creation/replay/return and full floor/checkpoint orchestration remain outside this suite; eye creator and beam effect are explicit stubs.',
        'PlayerItemPoof enqueue is real wrapper; poof network serialization/rendering is outside this suite.',
        'Real asset chance fields are supplied as Next .01 Eye .01 Special .1 Boss .05 Secret .01; altered Boss=0 cases are synthetic branch reachability only.')
}
$expected = @{
    'missing-prefix' = 'prefix-owner-flags-no-local-rng'; 'missing-cooldown' = 'cooldown-hook-rejects-stale-native-modifier'
    'missing-telefrag-hook' = 'telefrag-harmony-poof-FalseFalse'; 'missing-instantiate' = 'telefrag-harmony-poof-FalseFalse'
    'missing-flash-hook' = 'telefrag-harmony-flash-FalseTrue'; 'flash-transaction' = 'flash-does-not-retire-pending'
    'combat-eye' = 'combat-eye-falls-special'; 'forge-next' = 'product-noop-FORGEGEON'
    'special-first' = 'last-secret-native-selection'; 'metadata-route' = 'metadata-owner-flags-and-result'
    'metadata-flags' = 'metadata-owner-flags-and-result'; 'empty-half' = 'empty-result-half-client'
    'cooldown-full' = 'native-cooldown-scaled-1'; 'repeat-request' = 'request-retry-no-reroll-or-execute'
    'occupied-source' = 'source-occupancy-TrueFalse'; 'client-escape' = 'late-result-native-escape-and-half'
    'missing-native-reset-hook' = 'client-native-reset-is-suppressed'
    'early-telefrag' = 'arrival-slow-result-no-damage-False-True'
    'skip-arrival' = 'arrival-never-arrived-no-damage-False-False'
    'skip-telefrag-delay' = 'same-room-before-native-deadline-False'
    'same-room-unconfirmed' = 'same-room-result-withheld-no-telefrag-False'
    'movement-before-position' = 'same-room-async-blocked-no-telefrag-False'
    'missing-movement-hook' = 'same-room-native-deadline-effect-False'
    'skip-position-observation' = 'arrival-unobserved-no-damage-False-True'
    'reclaim-before-world' = 'confirmed-world-pending-not-reclaimed-True'
    'receipt-shares-arrival-deadline' = 'late-receipt-preserves-arrival-4.8-False-none'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')", "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath,
        (Join-Path $PSScriptRoot 'TeleporterPrototypeNativeStubs.cs'), (Join-Path $PSScriptRoot 'TeleporterPrototypeTests.cs'))
    $arguments += '/define:INSTALLED_PICKUP_FIXTURE', (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs')
    foreach ($name in 'CompatWireMap','CompatCatalogHello','CompatPickups') { $arguments += Join-Path $source "EtgMultiplayer$name.cs" }
    $compile = @(& $compiler @arguments 2>&1); $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; not negative-control evidence.' }
    $testOutput = @(& $executable $NegativeControl 2>&1); $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($testOutput | Where-Object { $_ -match '^ERROR ' })
    $summary = [regex]::Match(($testOutput -join "`n"), '(?m)^SUMMARY checks=(\d+) failures=(\d+) errors=(\d+) nativeUnityExecution=false\s*$')
    if (-not $summary.Success -or [int]$summary.Groups[1].Value -ne $result.checks -or
        [int]$summary.Groups[2].Value -ne $result.failures.Count -or [int]$summary.Groups[3].Value -ne $result.errors.Count -or $result.errors.Count) {
        throw 'Missing/mismatched summary or execution error; not behavioral evidence.'
    }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count) { throw 'Positive behavior failed.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $result.expectedFailure = $expected[$NegativeControl]
        if ($result.testExit -ne 1 -or $result.failures -notcontains ('FAIL ' + $result.expectedFailure)) { throw 'Named negative-control assertion not reached.' }
        $result.status = 'EXPECTED_BEHAVIOR_FAILURE'
    }
} catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        No-Reparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            No-Reparse $path
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch type/owner changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally { $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
}
