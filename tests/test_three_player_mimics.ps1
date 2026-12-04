#requires -Version 7.0
param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project ('build/third-mimics-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Host "THIRD_MIMICS_OUTPUT $output"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Member([string]$File, [string]$Name) {
    $text = [IO.File]::ReadAllText((Join-Path $project $File))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($found.Count -ne 1) { throw "Member count: $File $Name $($found.Count)" }
    $found[0].ToFullString()
}
$methods = (Member 'src/EtgMultiplayerMasteryHiddenFloor.cs' 'RemoveClientMimicChestAt') +
    (Member 'src/EtgMultiplayerEnvironment.cs' 'TryReplayChestMimicTransformed') +
    (Member 'src/EtgMultiplayerMod.cs' 'HandleEnemySpawn') +
    (Member 'src/EtgMultiplayerMod.cs' 'EnemyGuidFromSpawnPacket') +
    (Member 'src/EtgMultiplayerWorld.cs' 'TryReadEnemyDefinitionSampleSequence')
$generated = "using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $methods } }"
$sources = @('src/EtgMultiplayerMimicSources.cs','src/EtgMultiplayerReplicaDiscard.cs') | ForEach-Object { [IO.File]::ReadAllText((Join-Path $project $_)) }
$tick = Member 'src/EtgMultiplayerMod.cs' 'TickEnemyGhosts'
$remove = Member 'src/EtgMultiplayerMod.cs' 'HandleEnemyRemove'
$spawn = Member 'src/EtgMultiplayerMod.cs' 'MaterializeEnemySpawn'
$clear = Member 'src/EtgMultiplayerMod.cs' 'ClearEnemies'
if ($tick.IndexOf('TickReplicaDiscards();') -lt 0 -or $tick.IndexOf('TickReplicaDiscards();') -gt $tick.IndexOf('if (enemyStates.Count == 0)') -or
    $tick.IndexOf('TickClientMimicSources();') -lt 0 -or $tick.IndexOf('TickClientMimicSources();') -gt $tick.IndexOf('if (enemyStates.Count == 0)')) { throw 'Last-enemy maintenance wiring' }
if ($remove -notmatch 'if \(!streamedDeath && !HasCorpseGrace\(id\)\)\s+ScheduleReplicaDiscard\(st\);' -or
    $remove.IndexOf('ScheduleReplicaDiscard(st);') -gt $remove.LastIndexOf('enemyStates.Remove(id);') -or
    $remove.IndexOf('ConsumeClientMimicTerminalSource(id);') -lt 0) { throw 'Retirement admission wiring' }
if ($spawn -notmatch 'ResolveClientMimicBirth\(id, st\.actor\)' -or
    $spawn -notmatch 'RememberClientMimicSource\(id, st\.actor, spawnPosition\);' -or
    $clear -notmatch 'ClearClientMimicSources\(\);' -or $clear -notmatch 'ClearReplicaDiscards\(\);') { throw 'Birth/reset wiring' }
$cases = @(@{ name='current'; before=''; after=''; expected='' })
if ($Mutations) {
    $cases += @(
        @{ name='missing-success'; before='if (chest == null) return false;'; after='if (chest == null) return true;'; expected='channel-a-missing-retries' },
        @{ name='premature-completion'; before='if (room == null) return;'; after='if (room == null) { cleanedClientMimicIds.Add(wireId); return; }'; expected='missing-room-retries' },
        @{ name='no-channel-completion'; before='completedMimicChestSources.Add(id);'; after=''; expected='b-then-a-idempotent' },
        @{ name='no-cell-completion'; before='completedMimicChestCells.Add(position.ToIntVector2(VectorConversions.Floor));'; after=''; expected='a-then-b-no-second-shell' },
        @{ name='neighbor-cell'; before='((Vector2)c.transform.position).ToIntVector2(VectorConversions.Floor) != source.cell'; after='false'; expected='late-shell-birth-anchor-not-death-position' },
        @{ name='ambiguous-first'; before='if (best != null) return;'; after=''; expected='ambiguous-cell-kept' },
        @{ name='wall-admission'; before='actor.GetComponent<WallMimicController>() != null'; after='false'; expected='wall-mimic-kept' },
        @{ name='discard-needs-roster'; before='if (!IsClient || replicaDiscardBodies.Count == 0) return;'; after='if (!IsClient || enemyStates.Count == 0 || replicaDiscardBodies.Count == 0) return;'; expected='last-enemy-discarded' },
        @{ name='discard-by-id'; before='AIActor actor = lease.actor;'; after='EnemyState newer; AIActor actor = enemyStates.TryGetValue(7, out newer) ? newer.actor : lease.actor;'; expected='reused-id-keeps-new-actor' },
        @{ name='pool-token-survives'; before='ownsBody = false;'; after='ownsBody = true;'; expected='pool-reuse-kept-without-enemy-table' },
        @{ name='interrupt-show'; before='&& !presenting)'; after=')'; expected='active-show-kept' },
        @{ name='extend-duplicate'; before='if (pending != null && pending.ownsBody && ReferenceEquals(pending.actor, state.actor)) return;'; after='if (pending != null && pending.ownsBody && ReferenceEquals(pending.actor, state.actor)) { pending.deadline = Time.unscaledTime + 3f; return; }'; expected='duplicate-does-not-extend' },
        @{ name='pool-blocks-next-lifetime'; before='pending.ownsBody && ReferenceEquals(pending.actor, state.actor)'; after='ReferenceEquals(pending.actor, state.actor)'; expected='pooled-next-lifetime-retires' },
        @{ name='drop-seq0-before-seq5'; before='RememberClientMimicDefinition(id, data, positionOffset, haveSpawnSampleSequence, spawnSampleSequence);'; after=''; expected='seq0-then-seq5-cleans-birth-not-moved-preloaded-True' },
        @{ name='terminal-skips-consume'; before='if (pendingClientMimicSources.ContainsKey(id))'; after='if (false)'; expected='terminal-immediate-consumption-pedestal-False-load-False' },
        @{ name='tombstoned-skips-consume'; before='ConsumeClientMimicTerminalSource(id);'; after=''; expected='terminal-before-seq0-def-cleans' },
        @{ name='allow-nonzero-seq-birth'; before='if (!IsClient || !haveSpawnSampleSequence || spawnSampleSequence != 0'; after='if (!IsClient || !haveSpawnSampleSequence'; expected='nonzero-seq-and-wall-mimic-and-ordinary-chest-untouched' },
        @{ name='drop-null-actor-birth'; before='if (actor == null) return;'; after='pendingClientMimicBirths.Remove(id); if (actor == null) return;'; expected='birth-null-actor-retained-after-seq0-seq5' },
        @{ name='terminal-reports-false-success'; before='return cleanedClientMimicIds.Contains(id);'; after='return true;'; expected='terminal-admission-does-not-force-load-or-report-consumed' },
        @{ name='unbounded-resource-loads'; before='private const int MaxClientMimicResourceLoadsPerTick = 8;'; after='private const int MaxClientMimicResourceLoadsPerTick = 512;'; expected='bounded-resource-loads-with-null-failures' },
        @{ name='lost-birth-retry-rotation'; before='if (pendingClientMimicBirths.ContainsKey(id)) clientMimicBirthRetries.Enqueue(id);'; after='if (false) clientMimicBirthRetries.Enqueue(id);'; expected='bounded-resource-loads-third-tick' },
        @{ name='drop-collider-miss'; before='RememberClientMimicSource(id, actor, birth.position);'; after='pendingClientMimicBirths.Remove(id); RememberClientMimicSource(id, actor, birth.position);'; expected='missing-collider-retains-birth' },
        @{ name='restore-512-cap'; before='pendingClientMimicBirths.Add(id, new ClientMimicBirth'; after='if (pendingClientMimicBirths.Count >= 512) return; pendingClientMimicBirths.Add(id, new ClientMimicBirth'; expected='512-ordinary-births-do-not-drop-later-mimic' },
        @{ name='nonterminal-loaded-probe'; before='if (!birth.terminal && actor == null)'; after='if (false)'; expected='nonterminal-unknown-does-not-force-resource-load' },
        @{ name='resource-retry-without-throttle'; before='|| Time.unscaledTime < clientMimicSourceRetryAt'; after=''; expected='terminal-resource-retry-is-throttled' }
    )
}
$scratch = [Collections.Generic.List[string]]::new()
$results = [Collections.Generic.List[object]]::new()
try {
    foreach ($case in $cases) {
        $texts = @($generated) + $sources
        if ($case.before) {
            $hits = 0
            for ($index=0; $index -lt $texts.Count; $index++) {
                if ($texts[$index].Contains($case.before)) { $hits++; $texts[$index] = $texts[$index].Replace($case.before,$case.after) }
            }
            if ($hits -ne 1) { throw "Mutation anchor count $($case.name): $hits" }
        }
        $inputs = @()
        for ($index=0; $index -lt $texts.Count; $index++) {
            $path = Join-Path $output ($case.name + '-' + $index + '.cs')
            [IO.File]::WriteAllText($path, $texts[$index], [Text.UTF8Encoding]::new($false))
            $inputs += $path; $scratch.Add($path)
        }
        $exe = Join-Path $output ($case.name + '.exe'); $scratch.Add($exe)
        $args = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/nowarn:0649','/reference:System.dll','/reference:System.Core.dll',"/out:$exe") +
            $inputs + @(Join-Path $PSScriptRoot 'ThreePlayerMimicTests.cs')
        $compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" @args 2>&1)
        $compileExit = $LASTEXITCODE
        $compile | Set-Content -LiteralPath (Join-Path $output ($case.name + '-compile.txt'))
        if ($compileExit) { $compile; throw "Compile failed: $($case.name)" }
        $log = @(& $exe 2>&1); $exit = $LASTEXITCODE
        $log | Set-Content -LiteralPath (Join-Path $output ($case.name + '-result.txt'))
        $valid = if ($case.expected) { $exit -eq 1 -and ($log -contains ('FAIL ' + $case.expected)) } else { $exit -eq 0 }
        $results.Add([ordered]@{ name=$case.name; exit=$exit; expected=$case.expected; accepted=$valid })
        Write-Host "$($case.name): exit=$exit accepted=$valid"
        if (-not $valid) { $log; throw "Unexpected result: $($case.name)" }
    }
} finally {
    $results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'results.json')
    $directory = Get-Item -LiteralPath $output
    for ($ancestor=$directory; $null -ne $ancestor; $ancestor=$ancestor.Parent) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor' }
    }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.ExecutablePath -and
        $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($consumers.Count) { throw 'Scratch has active consumers' }
    foreach ($path in $scratch) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path
        if ($item.DirectoryName -ine $output -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch ownership changed' }
        Remove-Item -LiteralPath $path -Force
    }
}
exit 0
