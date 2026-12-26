#requires -Version 7.0
[CmdletBinding()]
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$index = New-PacketDomainIndex @PSBoundParameters
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }

$protocol = foreach ($name in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$name"
}
$writers = foreach ($name in 'WriteUInt16','WriteUInt32') {
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.ProjectileWire -Kind Method -Name $name).Source
}
$members = @(
    Source "T:$plugin.EnemyFormState"
    Source "F:$plugin.enemyFormState"
    Source "T:$plugin.EnemyFormDiagnosticBudgetCore"
    Source "F:$plugin.enemyFormDiagnosticBudget"
    foreach ($name in 'HandleEnemyForm','ApplyEnemyForm','TickEnemyFormClient','ClearEnemyForm') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
    }
)
# Project the spawn path in execution order, leaving unrelated Unity setup out of the fixture.
$owner = $index.Compilation.GetTypeByMetadataName($plugin)
$lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
$method = $lookup.Invoke($owner, [object[]]@('MaterializeEnemySpawn'))[0]
$spawn = $method.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None)
$binding = $spawn.Body.Statements | Where-Object { $_.ToString() -cmatch 'BindEnemyState|EnemyForm|enemyFormState' }
$pending = if ($index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EnemyFormPendingCore')) {
    Source 'T:EtgMultiplayer.EnemyFormPendingCore'
}
$fixture = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
    static class WireProtocol { $($protocol -join "`n") }
    static class ProjectileWire { $($writers -join "`n") }
    $(Source 'T:EtgMultiplayer.EnemyFormWire')
    static class EnemyFormReplication {
        $(Source 'M:EtgMultiplayer.EnemyFormReplication.AcceptSequence(System.Byte,System.Byte)')
    }
    $pending
    public class FormReceiver {
        $($members -join "`n")
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient = true, verboseLogs = false;
        static class Time { public static float unscaledTime; }
        class Material {}
        class Collider { public bool Enabled; }
        class Body { public bool CollideWithOthers = true; public Collider[] PixelColliders = new Collider[3]; }
        class AIActor {
            public object gameObject = new object();
            public bool IsGone;
            public Body specRigidbody = new Body();
        }
        class EnemyState {
            public AIActor actor = new AIActor();
            public bool displacerImage, wizardSpinCharmed;
            public byte wizardSpinPhase;
        }
        void LogEnemyFormClient() {}
        void LogBoth(string message) { throw new Exception(message); }
        bool EnemyFormTraceAll() { return false; }
        void EnemyFormTrace(string line) {}
        string EnemyFormGuid(AIActor actor) { return ""; }
        int EnemyFormClock() { return 0; }
        void ApplyDisplacerVisual(AIActor actor, EnemyFormWire.Record record) {}
        void ApplyKeybulletFade(AIActor actor, byte adapter, byte state) {}
        void TrackClientGunjurerSpin(int id, EnemyState state) {}

        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        void BindEnemyState(int id, EnemyState st) { enemyStates[id] = st; }
        AIActor Spawn(int id) {
            EnemyState st = new EnemyState();
            $($binding -join "`n")
            return st.actor;
        }
        void Send(ushort id, byte seq, bool hidden, byte state = 1) {
            var record = new EnemyFormWire.Record {
                id = id, seq = seq, state = state, adapter = EnemyFormWire.AdapterBloodbulon,
                flags = hidden ? (byte)(EnemyFormWire.FlagHidden | EnemyFormWire.FlagNoCollision) : (byte)0
            };
            HandleEnemyForm(EnemyFormWire.Build(ProtocolRevision, new[] { record }, 0, 1));
        }
        static void Check(bool ok, string reason) {
            if (!ok) throw new InvalidOperationException(reason);
        }
        void Exercise() {
            Time.unscaledTime = 10f;
            Send(17, 255, false);
            Send(18, 7, true);
            Send(17, 1, true);
            Send(17, 254, false);
            Send(17, 2, false, 99);
            Check(enemyFormState.Received == 5 && enemyFormState.Applied == 0, "receive before binding");
            var actor = Spawn(17);
            Check(actor.IsGone && !actor.specRigidbody.CollideWithOthers && enemyFormState.Applied == 1,
                "latest valid 0xD4 form lost at replica bind");
            Send(17, 255, false);
            Check(actor.IsGone && enemyFormState.Applied == 1, "old packet overrode replay");
            Send(17, 2, false);
            Check(!actor.IsGone && actor.specRigidbody.CollideWithOthers, "live update lost after replay");
            Check(!Spawn(17).IsGone && enemyFormState.Applied == 2, "replayed twice");
            Check(Spawn(18).IsGone, "binding consumed another entity's record");
            enemyStates.Remove(18);
            Send(18, 6, true);
            Check(!Spawn(18).IsGone, "old packet reused after unbind");

            Send(19, 3, true);
            Send(20, 3, true);
            Time.unscaledTime = 11f;
            Send(19, 3, true);
            Time.unscaledTime = 12f;
            TickEnemyFormClient();
            Check(!Spawn(20).IsGone, "expired record replayed");
            Check(Spawn(19).IsGone, "valid same-sequence refresh expired early");
            Send(21, 4, true);
            ClearEnemyForm();
            Check(!Spawn(21).IsGone, "pending record crossed floor boundary");
        }
        public static void Run() { new FormReceiver().Exercise(); }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.FormReceiver]::Run()
'PASS enemy form receive, bind, sequence wrap, refresh, expiry and reset'
