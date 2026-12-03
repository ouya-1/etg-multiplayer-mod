#requires -Version 7.0
param(
    [string]$GameRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [ValidateSet('none', 'remote-mine-detonates', 'remote-mine-skip-reset', 'mine-null-start', 'mine-no-retirement',
        'mine-missing-update-hook', 'decoy-missing-break-hook', 'mastery-retries-denials', 'mastery-keeps-host-base')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMasteryHiddenFloor.cs'))
$loot = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerWorldLoot.cs'))
$rules = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMasteryHiddenFloorRules.cs'))
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'H1ItemsRegressionTests.cs'))
function Get-Block([string]$text, [string]$declaration) {
    $match = [regex]::Match($text, "(?ms)^        $declaration\s*\{.*?^        \}")
    if (!$match.Success) { throw "Cannot bind product block: $declaration" }
    $match.Value
}
$methods = [ordered]@{}
foreach ($name in 'ClientRemoteMineDetonatePrefix', 'EmptyItemRoutine', 'ClientMineOrDecoyAuthorityPrefix',
    'ClientMineOrDecoyStartPrefix', 'SendClientMineWhenLandedRoutine', 'ClientSpawnObjectMineOrDecoyPostfix',
    'MaterializePersonalLootMasteryPrefix', 'CheckMasterySlotEligibility') {
    $methods[$name] = Get-Block $source "private (?:static )?[\w.]+ $name\([^)]*\)"
}
$methods['BackfillPersonalLootForLateJoins'] = Get-Block $loot 'private void BackfillPersonalLootForLateJoins\(\)'
$installer = Get-Block $source 'private void InstallMasteryAndHiddenFloorHooks\(Harmony harmony\)'
$hookType = [regex]::Match($installer, '(?m)^            Type hooks = [^;]+;').Value
$trapHooks = [regex]::Match($installer, '(?ms)^            MethodInfo spawnDoSpawn\b.*?(?=^            MethodInfo remoteMineDetonate\b)').Value
if (!$hookType -or !$trapHooks) { throw 'Cannot bind mine/decoy installer region' }
$methods['InstallClientTrapFixtureHooks'] = "private static void InstallClientTrapFixtureHooks(Harmony harmony) { $hookType`n$trapHooks }"
$members = @(Get-Block $loot 'private sealed class PersonalLootTemplate')
$members += [regex]::Matches($source, '(?m)^        private (?:readonly |static readonly )?[^;\r\n]+\b(?:RemoteMineExtantEffectField|ProximityMineSpawnTrapAction|RemoteMineDetonateTrapAction|DecoySpawnTrapAction|bossFlawlessEligibilityByRoom|masteryTemplateEligibility|masteryTemplateTokens)\s*=[^;]+;') | ForEach-Object Value

$mutation = switch ($NegativeControl) {
    'remote-mine-detonates' { 'ClientRemoteMineDetonatePrefix', 'RemoteMineExtantEffectField.SetValue(__instance, null);', '', 'remote mine did not detonate locally' }
    'remote-mine-skip-reset' { 'ClientRemoteMineDetonatePrefix', 'RemoteMineExtantEffectField.SetValue(__instance, null);', 'RemoteMineExtantEffectField.SetValue(__instance, null); return false;', 'remote mine must run native reset tail' }
    'mine-null-start' { 'ClientMineOrDecoyStartPrefix', '__result = EmptyItemRoutine();', '', 'suppressed Start supplies an empty enumerator' }
    'mine-no-retirement' { 'SendClientMineWhenLandedRoutine', 'UnityEngine.Object.Destroy(spawned);', '', 'tossed mine is retired after landing or session loss' }
    'mine-missing-update-hook' { 'InstallClientTrapFixtureHooks', 'harmony.Patch(proximityMineUpdate, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyAuthorityPrefix"));', '', 'ProximityMine.Update is registered with ClientMineOrDecoyAuthorityPrefix' }
    'decoy-missing-break-hook' { 'InstallClientTrapFixtureHooks', 'harmony.Patch(decoyOnBreak, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyAuthorityPrefix"));', '', 'Decoy.OnBreak is registered with ClientMineOrDecoyAuthorityPrefix' }
    'mastery-retries-denials' { 'MaterializePersonalLootMasteryPrefix', ' || !template.materializedOwners.Add(owner)', ' || (slot == 0 && !template.materializedOwners.Add(owner))', 'backfill grants eligible owner once and never retries settled denials' }
    'mastery-keeps-host-base' { 'MaterializePersonalLootMasteryPrefix', 'UnityEngine.Object.Destroy(template.pedestal.gameObject);', '', 'denied host deregisters and destroys the native pedestal' }
}
if ($NegativeControl -ne 'none') {
    $target, $anchor, $replacement, $expectedFailure = $mutation
    if (!$methods[$target].Contains($anchor)) { throw "Missing mutation anchor: $NegativeControl" }
    $methods[$target] = $methods[$target].Replace($anchor, $replacement)
} else {
    Add-Type -LiteralPath (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $GameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'))
    try {
        foreach ($typeName in 'ProximityMine', 'Decoy') {
            $type = $module.GetType($typeName)
            $start = $type.Methods | Where-Object { $_.Name -eq 'Start' -and $_.Parameters.Count -eq 0 }
            $callbackName = if ($typeName -eq 'ProximityMine') { 'Update' } else { 'OnBreak' }
            $callback = $type.Methods | Where-Object { $_.Name -eq $callbackName -and $_.Parameters.Count -eq 0 }
            if ($start.ReturnType.FullName -ne 'System.Collections.IEnumerator' -or $callback.ReturnType.FullName -ne 'System.Void') {
                throw "Native $typeName Start/$callbackName signatures changed"
            }
        }
        $remote = $module.GetType('RemoteMineItem').Methods | Where-Object Name -eq 'DoActiveEffect'
        $body = $remote.Body.Instructions
        $detonate = $body | Where-Object { $_.Operand.FullName -eq 'System.Void RemoteMineController::Detonate()' }
        $sprite = $body | Where-Object { $_.Operand.FullName -eq 'System.Int32 RemoteMineItem::m_originalSprite' }
        $active = $body | Where-Object { $_.Operand.FullName -eq 'System.Boolean PlayerItem::m_isCurrentlyActive' }
        $branch = $body | Where-Object { $_.OpCode.Code -in 'Brfalse', 'Brfalse_S' -and $_.Previous.Previous.Previous.Operand.Name -eq 'm_extantEffect' }
        if (!$detonate -or !$sprite -or !$active -or !$branch -or $branch.Operand.Offset -le $detonate.Offset -or
            $branch.Operand.Offset -gt $sprite.Offset -or $active.Offset -le $sprite.Offset -or
            $sprite.Next.Operand.Name -ne 'SetSprite' -or $active.OpCode.Code -ne 'Stfld' -or $active.Previous.OpCode.Code -ne 'Ldc_I4_0') {
            throw 'Native RemoteMineItem does not share the sprite and active reset tail when its mine is null'
        }
        Write-Output 'PASS Cecil: native mine/decoy callback signatures and remote mine null-effect reset tail'
    } finally { $module.Dispose() }
}

$binding = (@($members) + @($methods.Values)) -join "`n"
Add-Type -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue -TypeDefinition @"
$fixture
$rules
namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using UnityEngine;
    internal static class AccessTools
    {
        internal static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
        internal static MethodInfo Method(Type type, string name, Type[] argumentTypes)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null, argumentTypes, null);
        }
    }
    public partial class EtgMultiplayerPlugin
    {
        $binding
    }
}
"@
try {
    [EtgMultiplayer.EtgMultiplayerPlugin]::RunH1ItemsFixture()
} catch {
    if ($NegativeControl -eq 'none' -or $_.Exception.InnerException.Message -ne $expectedFailure) { throw }
    Write-Output "PASS negative control $NegativeControl rejected: $expectedFailure"
    return
}
if ($NegativeControl -ne 'none') { throw "Negative control was not detected: $NegativeControl" }
