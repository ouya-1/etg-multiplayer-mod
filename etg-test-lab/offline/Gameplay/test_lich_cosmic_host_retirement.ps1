#requires -Version 7
# Execute the host removal loop with the production sample table and boss retirement.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$combat = "$root/src/Gameplay/Combat"
$index = New-TestInputIndex -SourceFiles @(
    "$combat/EtgMultiplayerModEnemyLifecycle.cs",
    "$combat/EtgMultiplayerBosses.cs",
    "$combat/EtgMultiplayerLichCosmic.cs"
)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$snap = Get-TestMember -Index $index -Id "M:$plugin.BroadcastEnemySnap"
$loops = @($snap.Node.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
    $_.ToString().Contains('RemoveHostBossCandidate')
})
if ($loops.Count -ne 1) { throw 'Cannot isolate host enemy retirement' }
$entry = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.LichCosmicMaterialReplay.Entry'
$members = foreach ($id in "T:$plugin.LichCosmicsState", "F:$plugin.lichCosmicsState",
                         "P:$plugin.HasLiveBosses", "M:$plugin.RemoveHostBossCandidate(System.Int32)") {
    (Get-TestMember -Index $index -Id $id).Source
}
Add-Type -CompilerOptions '/langversion:5','/warn:0' -TypeDefinition @"
using System;
using System.Collections.Generic;
class Material {}
class Shader {}
class tk2dBaseSprite {}
class AIActor {}
class LichCosmicMaterialReplay { $($entry.Source) }
public class HostRetirement
{
    $($members -join [Environment]::NewLine)
    class EnemyState { public string guid; }
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    readonly HashSet<int> hostEnemyChildAnimCandidates = new HashSet<int>();
    readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
    readonly Dictionary<int, bool> bossChildrenRetirements = new Dictionary<int, bool>();
    float bossSendTimer;
    void RememberDeadEnemyGuid(int id, string guid) {}
    void RemoveEnemyState(int id) { enemyStates.Remove(id); }
    void DropBossActorVisual(int id) {}
    void DropBossChildren(int id, bool restore) {}
    void UpdateHostBlankBossCapEncounter() {}

    void Retire(List<int> removeIds)
    {
        $($loops[0])
    }

    public void Run()
    {
        var samples = lichCosmicsState.lichCosmics;
        foreach (int id in new[] { 5, 6 }) {
            hostBossCandidates[id] = enemyStates[id] = new EnemyState();
            samples[id] = new LichCosmicMaterialReplay.Entry { active = true, sequence = 7, nextSendAt = 1.5f };
        }
        enemyStates[9] = new EnemyState();
        Retire(new List<int> { 9, 5 });
        if (enemyStates.ContainsKey(9) || enemyStates.ContainsKey(5) || hostBossCandidates.ContainsKey(5))
            throw new Exception("Retired enemy survived the host sweep");
        if (samples.ContainsKey(5)) throw new Exception("Boss 5 retired but its cosmic sample survived");
        if (!hostBossCandidates.ContainsKey(6) || samples[6].sequence != 7 || samples[6].nextSendAt != 1.5f)
            throw new Exception("Live boss lost its sequence or resend deadline");
        Retire(new List<int> { 6 });
        if (samples.Count != 0 || HasLiveBosses || enemyStates.Count != 0)
            throw new Exception("Last host retirement left stale state");
    }
}
"@
[HostRetirement]::new().Run()
'LICH-COSMIC-HOST PASS: per-ID cleanup, survivor cadence, ordinary enemy and final retirement'
