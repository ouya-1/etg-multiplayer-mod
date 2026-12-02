#requires -Version 7.0
param(
    [string]$Product = (Join-Path $PSScriptRoot '../build/EtgMultiplayerMod.dll'),
    [string]$GameDirectory = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../src/EtgMultiplayerGoopNativeAdapter.cs'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
$goopMethods = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
} | ForEach-Object { $_.Identifier.ValueText } | Sort-Object -Unique)
$groups = [ordered]@{
    GoopNativeAdapter = $goopMethods
    GoopCallers = @('GoopBaselineCutCollectStep', 'GoopBaselineManifestSweepStep', 'GoopBaselineDrainStep',
        'GoopBaselineSweepComplete', 'GoopBaselineCoverStep', 'GoopHasNewerCellCreation', 'GoopCausalAddWritten',
        'GoopTransformCirclePrefix', 'GoopObserveAddRefresh', 'GoopAddChanged')
    EnemyStatus = @('ReadEnemyStatus')
    Corpses = @('RegisterCorpseFollower', 'HandleCorpseState')
    Projectiles = @('ReadHostProjectile', 'ApplyProjectileVisual')
}
$required = [ordered]@{
    GoopNativeAdapter = @('DeadlyDeadlyGoopManager::m_goopedCells', 'DeadlyDeadlyGoopManager::AddGoopedPosition',
        'DeadlyDeadlyGoopManager::RemoveGoopedPosition', 'DeadlyDeadlyGoopManager::IgniteCell',
        'DeadlyDeadlyGoopManager::SetDirty', 'DeadlyDeadlyGoopManager::ForceClearGoopsInCell')
    EnemyStatus = @('BehaviorSpeculator::m_extantStunVFX', 'GameActor::m_activeEffects',
        'GameActor::m_activeEffectData', 'GameActor::m_overrideColorSources')
    Corpses = @('DebrisObject::m_currentPosition')
    Projectiles = @('ProjectileTrailRendererController::isStopping')
    GoopCallers = @('EtgMultiplayer.EtgMultiplayerPlugin::GoopNativeCells')
}
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Product).Path)
try {
    $plugin = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $failures = @()
    foreach ($group in $groups.Keys) {
        $members = [Collections.Generic.HashSet[string]]::new()
        $reflect = $nameReads = $untyped = $box = $count = 0
        foreach ($name in $groups[$group]) {
            $methods = @($plugin.Methods | Where-Object { $_.Name -ceq $name -and $_.HasBody })
            if (!$methods.Count) { throw "Missing IL body for $group/$name" }
            foreach ($method in $methods) {
                $count++
                foreach ($ins in $method.Body.Instructions) {
                    $operand = $ins.Operand
                    if ($ins.OpCode.Name -eq 'box' -and $operand.FullName -eq 'IntVector2') { $box++ }
                    if ($operand -isnot [Mono.Cecil.MemberReference] -or !$operand.DeclaringType) { continue }
                    $owner = $operand.DeclaringType.FullName
                    [void]$members.Add("${owner}::$($operand.Name)")
                    if ($owner -eq 'System.Reflection.MemberInfo' -and $operand.Name -eq 'get_Name') { $nameReads++ }
                    elseif ($owner -like 'System.Reflection.*' -or $owner -eq 'HarmonyLib.AccessTools' -or
                        ($owner -eq 'System.Type' -and $operand.Name -match '^Get(Field|Property|Method|Member|NestedType)')) { $reflect++ }
                    if ($owner -eq 'System.Collections.IDictionary') { $untyped++ }
                }
            }
        }
        $missing = @($required[$group] | Where-Object { !$members.Contains($_) })
        Write-Output "$group methods=$count reflect_ops=$reflect metadata_name_reads=$nameReads IDictionary_ops=$untyped IntVector2_box=$box missing_direct=$($missing -join ',')"
        if ($reflect -or $untyped -or $box -or $missing.Count) { $failures += $group }
    }
    if ($plugin.NestedTypes.Name -contains 'GoopNativeLens') { $failures += 'GoopNativeLens' }
    if ($failures.Count) { throw "Publicized IL check failed for $($failures -join ', ')" }
} finally { $assembly.Dispose() }
