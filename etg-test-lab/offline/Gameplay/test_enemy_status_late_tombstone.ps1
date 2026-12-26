#requires -Version 7.0
$ErrorActionPreference = 'Stop'

foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}

$sourcePath = Join-Path $PSScriptRoot '../../../src/Gameplay/Combat/EtgMultiplayerEnemyStatus.cs'
$source = Get-Content -LiteralPath $sourcePath -Raw
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
$errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw "status syntax: $($errors -join [Environment]::NewLine)" }
$methods = @($tree.GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'HandleEnemyStatus' })
if ($methods.Count -ne 1) { throw "expected one HandleEnemyStatus, found $($methods.Count)" }

$harness = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
    public struct Color {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
}
public class AIActor {}
public class EnemyState { public AIActor actor; }
public static class EnemyStatusWire {
    public const int HeaderSize=8, FlashColliderOffset=12, EliteKindOffset=16;
}
public class EnemyStatusLateTombstoneHarness {
    const int EnemyStatusRecordSize=17;
    class EnemyStatusCounters { public int enemyStatusReceived, enemyStatusMissing; }
    class PendingEnemyStatus {}
    readonly EnemyStatusCounters enemyStatusState = new EnemyStatusCounters();
    readonly Dictionary<int, uint> enemyStatusSequenceSeen = new Dictionary<int, uint>();
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    readonly Dictionary<int, PendingEnemyStatus> enemyStatusPending = new Dictionary<int, PendingEnemyStatus>();
    readonly HashSet<int> tombstones = new HashSet<int>();
    int deferred, applied;
    bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
    void DeferEnemyStatus(int id, byte flags, Color tint, byte flashSeq, int flashCollider, byte eliteKind)
    { enemyStatusPending[id] = new PendingEnemyStatus(); deferred++; }
    void ReceiveEnemyFlashSequence(int id, byte flashSeq, int flashCollider) {}
    void ApplyEnemyStatusToActor(int id, AIActor actor, byte flags, Color tint, byte eliteKind) { applied++; }
    $($methods[0].ToFullString())
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static byte[] Frame(params int[] ids) {
        byte[] data = new byte[8 + EnemyStatusRecordSize * ids.Length];
        data[6] = (byte)ids.Length;
        for (int i=0; i<ids.Length; i++) {
            int off = 8 + EnemyStatusRecordSize * i;
            Array.Copy(BitConverter.GetBytes((ushort)ids[i]), 0, data, off, 2);
            data[off + 2] = 1;
            data[off + 3] = 10; data[off + 4] = 20; data[off + 5] = 30; data[off + 6] = 255;
            data[off + 7] = 2;
            Array.Copy(BitConverter.GetBytes((uint)(100 + i)), 0, data, off + 8, 4);
            Array.Copy(BitConverter.GetBytes(-1), 0, data, off + 12, 4);
            data[off + 16] = 0;
        }
        return data;
    }
    public void Run() {
        tombstones.Add(7);
        HandleEnemyStatus(Frame(7));
        Check(enemyStatusState.enemyStatusReceived == 1, "late tombstone packet was not received");
        Check(enemyStatusState.enemyStatusMissing == 0 && deferred == 0, "tombstone entered missing/deferred path");
        Check(enemyStatusPending.Count == 0 && !enemyStatusSequenceSeen.ContainsKey(7), "tombstone consumed pending state or sequence");

        HandleEnemyStatus(Frame(8));
        Check(enemyStatusState.enemyStatusMissing == 1 && deferred == 1 && enemyStatusPending.ContainsKey(8), "unbound live enemy did not defer");
        Check(enemyStatusSequenceSeen.ContainsKey(8), "deferred live enemy sequence was not remembered");

        enemyStates[9] = new EnemyState { actor = new AIActor() };
        HandleEnemyStatus(Frame(9));
        Check(applied == 1 && !enemyStatusPending.ContainsKey(9), "bound live enemy did not apply");
        Check(enemyStatusState.enemyStatusReceived == 3, "receiver count drifted");
    }
}
"@
$code = $harness
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $code
[EnemyStatusLateTombstoneHarness]::new().Run()
'ENEMY-STATUS-LATE-TOMBSTONE PASS: tombstones drop late records, live missing records defer, bound records apply'
