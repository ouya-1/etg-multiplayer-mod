#requires -Version 7
# Execute the host removal loop with the production form and cosmic sample tables.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$combat = "$root/src/Gameplay/Combat"
$index = New-TestInputIndex -SourceFiles @(
    "$combat/EtgMultiplayerModEnemyLifecycle.cs",
    "$combat/EtgMultiplayerEnemyReplicaLifecycle.cs",
    "$root/src/Networking/EtgMultiplayerEnemyFormWire.cs",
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
$record = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyFormWire.Record'
$members = foreach ($id in "T:$plugin.LichCosmicsState", "F:$plugin.lichCosmicsState",
                         "T:$plugin.EnemyFormState", "F:$plugin.enemyFormState",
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
class EnemyFormWire { $($record.Source) }
class EnemyFormPendingCore {}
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
        // ID 0 was pruned from enemyStates before the common removal loop.
        var forms = enemyFormState.LastSent;
        var skipped = enemyFormState.Skipped;
        forms[0] = new EnemyFormWire.Record { id = 0, seq = 1 };
        foreach (int id in new[] { 7, 8, 9, 10 }) enemyStates[id] = new EnemyState();
        forms[7] = new EnemyFormWire.Record { id = 7, seq = 2 };
        forms[8] = new EnemyFormWire.Record { id = 8, seq = 3 };
        skipped.Add(9);
        skipped.Add(10);
        Retire(new List<int> { 0, 7, 9, 5 });
        if (forms.ContainsKey(0) || forms.ContainsKey(7) || skipped.Contains(9))
            throw new Exception("Retired enemy kept its form sample or skip marker");
        if (forms[8].seq != 3 || !skipped.Contains(10))
            throw new Exception("Live enemy lost its form sequence or skip marker");
        if (enemyStates.ContainsKey(9) || enemyStates.ContainsKey(5) || hostBossCandidates.ContainsKey(5))
            throw new Exception("Retired enemy survived the host sweep");
        if (samples.ContainsKey(5)) throw new Exception("Boss 5 retired but its cosmic sample survived");
        if (!hostBossCandidates.ContainsKey(6) || samples[6].sequence != 7 || samples[6].nextSendAt != 1.5f)
            throw new Exception("Live boss lost its sequence or resend deadline");
        Retire(new List<int> { 6, 8, 10 });
        if (forms.Count != 0 || skipped.Count != 0)
            throw new Exception("Last host retirement left form records");
        if (samples.Count != 0 || HasLiveBosses || enemyStates.Count != 0)
            throw new Exception("Last host retirement left stale state");
    }
}
"@
[HostRetirement]::new().Run()
'LICH-COSMIC-HOST PASS: cosmic and form cleanup, survivor cadence, pruned ID and final retirement'
