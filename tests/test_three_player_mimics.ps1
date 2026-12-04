#requires -Version 7.0
param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project ('build/third-mimics-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $output
Write-Host "THIRD_MIMICS_OUTPUT $output"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

# Static contract checks for Mechanism A
if (Test-Path (Join-Path $project 'src/EtgMultiplayerMimicSources.cs')) {
    throw 'EtgMultiplayerMimicSources.cs must be deleted'
}
$envText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnvironment.cs'))
$modText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$masteryText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMasteryHiddenFloor.cs'))
$npcText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerNpcPersonalRewards.cs'))

foreach ($removed in @('RememberClientMimicDefinition','ResolveClientMimicBirth','ConsumeClientMimicTerminalSource',
    'RememberClientMimicSource','TickClientMimicSources','ClearClientMimicSources','RemoveClientMimicChestAt','cleanedClientMimicIds')) {
    if ($modText.Contains($removed) -or $masteryText.Contains($removed)) {
        throw "Deleted mimic symbol still referenced: $removed"
    }
}
if ($envText.Contains('if (kind == EnvironmentChest && packet[24] == EnvironmentBroken && (packet[27] & 4) == 0)')) {
    throw 'Legacy (Chest, Broken) mimic borrow must be removed'
}
if (-not $envText.Contains('if (kind == EnvironmentChest && packet[24] == EnvironmentChestMimicTransformed)')) {
    throw 'Missing Gate 6 route for (EnvironmentChest, EnvironmentChestMimicTransformed)'
}
if (-not $envText.Contains('if (kind == EnvironmentPedestal && packet[24] == EnvironmentBroken)')) {
    throw 'Missing Gate 6 route for (EnvironmentPedestal, EnvironmentBroken)'
}
if (-not $envText.Contains('packet[EnvironmentFlipDirectionOffset] != 0 || (packet[27] & 4) != 0')) {
    throw 'Missing Gate 2 packet[26]==0 && (packet[27]&4)==0 guard for Chest mimic'
}
if (-not $envText.Contains('status != EnvironmentBroken || packet[EnvironmentFlipDirectionOffset] != 0 || packet[27] != 0')) {
    throw 'Missing Gate 2 packet[26]==0 && packet[27]==0 guard for Pedestal mimic'
}
if (-not $npcText.Contains('plugin.PublishEnvironmentState(state, EnvironmentChestMimicTransformed);')) {
    throw 'Host Chest.DoMimicTransformation must publish EnvironmentChestMimicTransformed'
}
if (-not $masteryText.Contains('plugin.PublishEnvironmentState(state, EnvironmentBroken);') -or -not $masteryText.Contains('EnvironmentPedestal')) {
    throw 'Host RewardPedestal.DoMimicTransformation must publish (EnvironmentPedestal, EnvironmentBroken)'
}
if (-not $masteryText.Contains('primary.OnChestBroken(primary, null);') -or -not $masteryText.Contains('StaticReferenceManager.AllEnemies.Remove(st.actor);')) {
    throw 'HandleClientMimicDeathCleanup must keep OnChestBroken and IsGone/AllEnemies.Remove'
}

function ExtractMembers([string]$File, [string[]]$Names) {
    $text = [IO.File]::ReadAllText((Join-Path $project $File))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $plugin = $root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($name in $Names) {
        $nodes = @($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and ($_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -ne 1) { throw "Expected 1 member $File.$name, found $($nodes.Count)" }
        $nodes[0].ToFullString()
    }
}

$extracted = @()
$extracted += ExtractMembers 'src/EtgMultiplayerTrapAndFuseRules.cs' @('EnvironmentChestMimicTransformed')
$extracted += ExtractMembers 'src/EtgMultiplayerEnvironment.cs' @(
    'EnvironmentPacketSize','EnvironmentMinor','EnvironmentMajor','EnvironmentObject','EnvironmentTableSpawn',
    'EnvironmentChest','EnvironmentTrap','EnvironmentColumn','EnvironmentPedestal','EnvironmentFlipDirectionOffset',
    'EnvironmentState','completedMimicChestSources','completedMimicPedestalSources',
    'IsReplicaOrConvertedPedestal','FrozenEnvironmentIdOf','FreezeEnvironmentId','EnvironmentId','ComputeEnvironmentId',
    'TryReplayChestMimicTransformed','FindNativeRewardPedestal','TryReplayPedestalMimicTransformed'
)
$extracted += ExtractMembers 'src/EtgMultiplayerChestCarrySource.cs' @('FindChestCarrySource')
$product = "using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    (($extracted -join "`n") + "`n}}").Replace("`r`n", "`n")

$cases = @(@{ name='current'; before=''; after=''; expected='' })
if ($Mutations) {
    $cases += @(
        @{ name='missing-chest-returns-true'; before='if (chest == null) return false;'; after='if (chest == null) return true;'; expected='A4-chest-early-terminal-defers-then-cleans' },
        @{ name='missing-pedestal-returns-true'; before="RewardPedestal pedestal = FindNativeRewardPedestal(id);
            if (pedestal == null) return false;"; after="RewardPedestal pedestal = FindNativeRewardPedestal(id);
            if (pedestal == null) return true;"; expected='A4-pedestal-early-terminal-defers-then-cleans' },
        @{ name='skip-frozen-id-pedestal'; before='|| kind == EnvironmentChest || kind == EnvironmentPedestal)'; after='|| kind == EnvironmentChest)'; expected='A2-pedestal-mimic-cleans-frozen-id-skips-replica-and-neighbor' },
        @{ name='reintroduce-1-32-coord-filter'; before='if (candidate == null || EnvironmentId(EnvironmentChest, candidate) != id) continue;'; after='if (candidate == null || EnvironmentId(EnvironmentChest, candidate) != id) continue; if (Math.Abs(candidate.transform.position.x - position.x) > 1f / 32f) continue;'; expected='A1-chest-mimic-cleans-frozen-id-keeps-neighbor' },
        @{ name='require-seq0-gate'; before='if (completedMimicChestSources.Contains(id)) return true;'; after='if (lastReceivedEnemySeq != 0) return false; if (completedMimicChestSources.Contains(id)) return true;'; expected='A3-seq0-lost-still-cleans-via-channel-a' }
    )
}

foreach ($case in $cases) {
    $srcText = $product
    if ($case.before) {
        if ([regex]::Matches($srcText, [regex]::Escape($case.before)).Count -ne 1) { throw "Mutation anchor count $($case.name)" }
        $srcText = $srcText.Replace($case.before, $case.after)
    }
    $prodPath = Join-Path $output ($case.name + '-prod.cs')
    $exePath = Join-Path $output ($case.name + '.exe')
    [IO.File]::WriteAllText($prodPath, $srcText, [Text.UTF8Encoding]::new($false))
    $cscArgs = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/nowarn:0169,0414,0649','/reference:System.dll','/reference:System.Core.dll',"/out:$exePath", $prodPath, (Join-Path $PSScriptRoot 'ThreePlayerMimicTests.cs'))
    $compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" @cscArgs 2>&1)
    if ($LASTEXITCODE -ne 0) { $compile; throw "Compile failed: $($case.name)" }
    $log = @(& $exePath 2>&1)
    $exit = $LASTEXITCODE
    $valid = if ($case.expected) { $exit -eq 1 -and ($log -contains ('FAIL ' + $case.expected)) } else { $exit -eq 0 }
    Write-Host "$($case.name): exit=$exit accepted=$valid"
    if (-not $valid) { $log; throw "Unexpected result: $($case.name)" }
}
Write-Host "THREE_PLAYER_MIMICS_ALL_PASSED"
exit 0