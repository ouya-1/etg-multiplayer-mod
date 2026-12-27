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
    Source "F:$plugin.pendingTransmogrifiedIds"
    Source "T:$plugin.PendingEnemyStatus"
    Source "F:$plugin.enemyStatusPending"
    Source "F:$plugin.enemyStatusSequenceSeen"
    Source "T:$plugin.EnemyFormDiagnosticBudgetCore"
    Source "F:$plugin.enemyFormDiagnosticBudget"
    Source "M:$plugin.DiscardPendingEnemyUpdates(System.Int32)"
    Source "M:$plugin.IsEnemyTombstoned(System.Int32)"
    foreach ($name in 'HandleEnemyForm','ApplyEnemyForm','TickEnemyFormClient','ClearEnemyForm','ApplyEnemyTerminal','ConfigureEnemyHitCollider') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
    }
)
# Project the spawn path in execution order, leaving unrelated Unity setup out of the fixture.
$owner = $index.Compilation.GetTypeByMetadataName($plugin)
$lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
$visual = $lookup.Invoke($owner, [object[]]@('ApplyDisplacerVisual'))[0]
$method = $lookup.Invoke($owner, [object[]]@('MaterializeEnemySpawn'))[0]
$spawn = $method.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None)
$binding = $spawn.Body.Statements | Where-Object { $_.ToString() -cmatch 'BindEnemyState|ApplyEnemyTerminal|EnemyForm|enemyFormState|pendingTransmogrifiedIds' }
$method = $lookup.Invoke($owner, [object[]]@('SwapOrMaterializeTransmogrifiedReplica'))[0]
$transmogrify = $method.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None)
# Only the direct creation path binds a new state. The existing-actor path configures its own collider.
$directBinding = $transmogrify.Body.Statements | Where-Object {
    $_.ToString() -cmatch 'BindEnemyState|ApplyEnemyTerminal|EnemyForm|enemyFormState|^ConfigureEnemyHitCollider'
}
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
        $(Source 'F:EtgMultiplayer.EnemyFormReplication.DisplacerFadeProperty')
        $(Source 'M:EtgMultiplayer.EnemyFormReplication.AcceptSequence(System.Byte,System.Byte)')
    }
    $pending
    public class FormReceiver {
        $($members -join "`n")
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient = true, verboseLogs = false;
        static class Time { public static float unscaledTime; }
        class Material {
            public int colorWrites;
            float fade;
            public float GetFloat(string key) { return fade; }
            public void SetFloat(string key, float value) { fade = value; }
            public void SetColor(string key, Color value) { colorWrites++; }
            public void EnableKeyword(string key) {}
            public void DisableKeyword(string key) {}
        }
        struct Color {
            public float a;
            public Color(float r, float g, float b, float alpha) { a = alpha; }
        }
        class Renderer { public Material material = new Material(); }
        class tk2dBaseSprite {
            public Renderer renderer = new Renderer();
            public Material outline;
            public bool usesOverrideMaterial;
        }
        class tk2dSprite { public Color color; }
        class Shadow { public T GetComponent<T>() where T : class { return null; } }
        static class SpriteOutlineManager {
            public static Material GetOutlineMaterial(tk2dBaseSprite sprite) { return sprite.outline; }
        }
        class Collider { public bool Enabled; }
        struct Vector2 { public static Vector2 zero; }
        class SpeculativeRigidbody {
            public bool enabled = true, CollideWithOthers = true, CollideWithTileMap;
            public Vector2 Velocity;
            public Collider[] PixelColliders = new Collider[3];
            public void Reinitialize() {}
        }
        class AIActor {
            public tk2dBaseSprite sprite = new tk2dBaseSprite();
            public Shadow ShadowObject;
            public int GetInstanceID() { return instanceId; }
            static int serial = 1000;
            readonly int instanceId = serial++;
            public void SetOutlines(bool enabled) { sprite.outline = enabled ? new Material() : null; }
            public object gameObject = new object();
            public bool IsGone, IsTransmogrified;
            public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        }
        class Replica { public bool engaged; public ushort wireId; }
        class EnemyState {
            public AIActor actor = new AIActor();
            public Replica replica = new Replica();
            public ushort wireId;
            public bool clientTerminal, hittable, gone, engaged;
            public bool displacerImage, wizardSpinCharmed;
            public byte wizardSpinPhase;
        }
        float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        readonly Dictionary<int, object> pendingDeathDescriptors = new Dictionary<int, object>();
        void HideTerminalMuleShadow(EnemyState state) {}
        void NeutralizeReplicaTouchDamage(EnemyState state) {}
        void LogEnemyFormClient() {}
        void LogBoth(string message) { throw new Exception(message); }
        bool EnemyFormTraceAll() { return false; }
        void EnemyFormTrace(string line) {}
        string EnemyFormGuid(AIActor actor) { return ""; }
        int EnemyFormClock() { return 0; }
        readonly HashSet<int> clientBossPlayCandidates = new HashSet<int>();
        readonly HashSet<int> clientGunjurerSpins = new HashSet<int>();
        $(Source "F:$plugin.DisplacerOutlineKeyword")
        $($visual.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None))
        $(Source "M:$plugin.DropClientSpecialEnemyReplica(System.Int32)")
        void ApplyKeybulletFade(AIActor actor, byte adapter, byte state) {}
        void TrackClientGunjurerSpin(int id, EnemyState state) {}

        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly Dictionary<int, float> removedEnemyIds = new Dictionary<int, float>();
        readonly HashSet<int> exactDeadEnemyIds = new HashSet<int>();
        readonly HashSet<int> pendingToadieEvents = new HashSet<int>();
        readonly HashSet<int> pendingEnemySpawnAt = new HashSet<int>();
        readonly HashSet<int> pendingEnemyPoses = new HashSet<int>();
        class HealthState {
            public readonly HashSet<int> enemyHealthPending = new HashSet<int>();
            public readonly HashSet<int> enemyHealthSeqSeen = new HashSet<int>();
            public readonly HashSet<int> enemyHealthMirrored = new HashSet<int>();
            public readonly HashSet<int> enemyHealthLogAt = new HashSet<int>();
        }
        readonly HealthState enemyHealthState = new HealthState();
        void BindEnemyState(int id, EnemyState st) { enemyStates[id] = st; }
        AIActor Spawn(int id) {
            EnemyState st = new EnemyState { wireId = (ushort)id };
            $($binding -join "`n")
            return st.actor;
        }
        void Send(ushort id, byte seq, bool hidden, byte state = 1, byte adapter = EnemyFormWire.AdapterBloodbulon) {
            var record = new EnemyFormWire.Record {
                id = id, seq = seq, state = state, adapter = adapter,
                flags = hidden ? (byte)(EnemyFormWire.FlagHidden | EnemyFormWire.FlagNoCollision) : (byte)0
            };
            HandleEnemyForm(EnemyFormWire.Build(ProtocolRevision, new[] { record }, 0, 1));
        }
        static void Check(bool ok, string reason) {
            if (!ok) throw new InvalidOperationException(reason);
        }
        static bool TerminalIntact(AIActor actor) {
            return actor.IsGone && !actor.specRigidbody.CollideWithOthers && !actor.specRigidbody.enabled;
        }
        EnemyState SpawnTransmogrified(int newEntityId) {
            EnemyState st = new EnemyState { wireId = (ushort)newEntityId };
            $($directBinding -join "`n")
            return st;
        }
        void ExerciseTransmogrifiedBirth() {
            Send(25, 5, false);
            Send(26, 7, true);
            Send(25, 7, true);
            EnemyState st = SpawnTransmogrified(25);
            Check(st.actor.IsGone && !st.actor.specRigidbody.CollideWithOthers && enemyFormState.Applied == 1,
                "transmogrified replica missed its latest pending form");
            Check(Spawn(26).IsGone && enemyFormState.Applied == 2, "direct creation consumed another form");
            Send(25, 6, false);
            Check(st.actor.IsGone && enemyFormState.Applied == 2, "old form overrode transmogrified replica");
            Send(25, 8, false);
            Check(!st.actor.IsGone && enemyFormState.Applied == 3, "new form lost after direct creation");
            Check(!Spawn(25).IsGone && enemyFormState.Applied == 3, "direct creation left a form for replay");

            // Direct creation can run in packet handling before the periodic expiry sweep.
            Time.unscaledTime = 20f;
            Send(27, 9, true);
            Send(28, 9, true);
            Time.unscaledTime = 21f;
            Send(28, 9, true);
            Time.unscaledTime = 22f;
            var expired = SpawnTransmogrified(27).actor;
            Check(!expired.IsGone && enemyFormState.Applied == 3 && !enemyFormState.SeqSeen.ContainsKey(27),
                "expired form at direct birth: hidden=" + expired.IsGone + ", applied=" + enemyFormState.Applied);
            Check(SpawnTransmogrified(28).actor.IsGone && enemyFormState.Applied == 4,
                "same-sequence refresh lost before direct birth");
            Send(27, 10, true);
            Check(expired.IsGone && enemyFormState.Applied == 5, "live form lost after pending expiry");
        }
        void ExerciseCollisionBeforeSnapshot() {
            var actor = Spawn(24);
            var enemy = enemyStates[24];
            enemy.hittable = false;
            ConfigureEnemyHitCollider(enemy);
            var body = actor.specRigidbody;
            Check(body.enabled && !body.CollideWithOthers, "initial collision setup");

            Send(24, 1, false, 1, EnemyFormWire.AdapterWizardSpin);
            Check(enemy.wizardSpinPhase == 1, "wizard phase lost before first snapshot");
            Check(!body.CollideWithOthers, "form enabled collision before first snapshot");
            Send(24, 1, false, 1, EnemyFormWire.AdapterWizardSpin);
            Check(!body.CollideWithOthers, "same-sequence refresh enabled collision");

            enemy.hittable = true;
            Send(24, 1, false, 1, EnemyFormWire.AdapterWizardSpin);
            Check(body.CollideWithOthers, "hittable replica did not recover on refresh");
            Send(24, 2, true, 1, EnemyFormWire.AdapterWizardSpin);
            Check(!body.CollideWithOthers, "form could not disable collision");
        }
        void ExerciseTerminal() {
            var bound = Spawn(22);
            Send(22, 1, false);
            ApplyEnemyTerminal(enemyStates[22], 0L);
            Check(TerminalIntact(bound), "terminal transition failed before form refresh");
            Send(22, 1, false);

            Send(23, 1, false, 1, EnemyFormWire.AdapterWizardSpin);
            pendingDeathDescriptors.Add(23, new object());
            var deferred = Spawn(23);
            Check(enemyStates[23].wizardSpinPhase == 1, "pending wizard presentation was dropped");
            Check(TerminalIntact(bound) && TerminalIntact(deferred),
                "terminal gone/collides/enabled after 0xD4: direct=" + bound.IsGone + "/" +
                bound.specRigidbody.CollideWithOthers + "/" + bound.specRigidbody.enabled +
                " pending=" + deferred.IsGone + "/" + deferred.specRigidbody.CollideWithOthers +
                "/" + deferred.specRigidbody.enabled);
        }
        void ExerciseFullTableAtExpiry(bool tickFirst) {
            Time.unscaledTime = 10f;
            for (ushort id = 1; id <= 512; id++) Send(id, 7, true);
            Time.unscaledTime = 11f;
            Send(1, 7, true);
            Send(513, 8, true);
            Check(enemyFormState.Unknown == 1, "full live table accepted overflow");

            Time.unscaledTime = 12f;
            if (tickFirst) TickEnemyFormClient();
            Send(514, 9, true);
            if (!tickFirst) TickEnemyFormClient();
            var fresh = Spawn(514);
            Check(fresh.IsGone && !fresh.specRigidbody.CollideWithOthers && enemyFormState.Unknown == 1,
                "full form table: tickFirst=" + tickFirst + ", hidden=" + fresh.IsGone + ", unknown=" + enemyFormState.Unknown);
            Check(SpawnTransmogrified(1).actor.IsGone, "expired slots displaced the refreshed form");
            Check(!Spawn(2).IsGone && !Spawn(513).IsGone && enemyFormState.Applied == 2,
                "expired or overflow form replayed");
            Send(514, 8, false);
            Check(fresh.IsGone && enemyFormState.Applied == 2, "late form replaced the new birth state");
            Send(514, 10, false);
            Check(!fresh.IsGone && enemyFormState.Applied == 3, "live update lost after full-table replay");
        }
        void ExerciseRetirement() {
            // Leave two slots for live births. Exercise both packet orders in one frame.
            for (ushort id = 1; id <= 510; id++) Send(id, 1, true);
            Send(511, 1, true);
            pendingTransmogrifiedIds.Add(510);
            pendingTransmogrifiedIds.Add(511);
            DiscardPendingEnemyUpdates(511);
            exactDeadEnemyIds.Add(511);
            DiscardPendingEnemyUpdates(511);
            Check(!pendingTransmogrifiedIds.Contains(511), "retired birth kept its transmogrify marker");
            Send(511, 1, true);
            removedEnemyIds[512] = Time.unscaledTime;
            Send(512, 1, true);
            Send(513, 1, true);
            Send(514, 1, true);
            var first = Spawn(513);
            var second = Spawn(514);
            Check(first.IsGone && second.IsGone && enemyFormState.Received == 515 && enemyFormState.Unknown == 0,
                "retired forms displaced live births: hidden=" + first.IsGone + "/" + second.IsGone +
                " unknown=" + enemyFormState.Unknown);
            DiscardPendingEnemyUpdates(513);
            exactDeadEnemyIds.Add(513);
            enemyStates.Remove(513);
            Check(!enemyFormState.SeqSeen.ContainsKey(513), "retired replica kept its form sequence");
            DiscardPendingEnemyUpdates(513);
            Send(513, 2, false);
            Check(!enemyFormState.SeqSeen.ContainsKey(513), "late form restored a retired sequence");
            Send(514, 255, false);
            Check(second.IsGone, "retirement lost another replica's sequence");
            Send(514, 2, false);
            Check(!second.IsGone, "retirement blocked a live form update");
            var live = Spawn(510);
            Check(Spawn(1).IsGone && live.IsGone, "retirement discarded another pending form");
            Check(live.IsTransmogrified && !pendingTransmogrifiedIds.Contains(510),
                "surviving birth did not consume its transmogrify marker");
        }
        void SendOutline(ushort id, byte seq, bool enabled) {
            var record = new EnemyFormWire.Record {
                id = id, seq = seq, adapter = EnemyFormWire.AdapterDisplacer,
                flags = enabled ? EnemyFormWire.FlagDisplacerOutline : (byte)0
            };
            HandleEnemyForm(EnemyFormWire.Build(ProtocolRevision, new[] { record }, 0, 1));
        }
        void ExerciseOutlines() {
            var live = Spawn(0);
            Spawn(2);
            SendOutline(0, 1, true);
            SendOutline(2, 1, true);
            var cache = enemyFormState.DisplacerOutlineMaterials;
            Check(cache.Count == 2, "missing independent outlines");
            DropClientSpecialEnemyReplica(2);
            enemyStates.Remove(2);
            Check(cache.Count == 1, "retired replica kept its outline material");
            SendOutline(0, 1, true);
            Check(live.sprite.outline.colorWrites == 1, "same material recolored on refresh");
            live.sprite.outline = new Material();
            SendOutline(0, 1, true);
            Check(live.sprite.outline.colorWrites == 1, "replacement outline skipped");
            SendOutline(0, 2, false);
            Check(cache.Count == 0 && live.sprite.outline == null, "disabled outline retained");
            SendOutline(0, 3, true);
            Check(cache.Count == 1, "outline did not return");
            DropClientSpecialEnemyReplica(0);
            Check(cache.Count == 0, "last replica kept its outline material");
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
            enemyStates[17].hittable = true;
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
            ExerciseTerminal();
            ExerciseCollisionBeforeSnapshot();
        }
        public static void Run() {
            new FormReceiver().Exercise();
            new FormReceiver().ExerciseTransmogrifiedBirth();
            new FormReceiver().ExerciseRetirement();
            new FormReceiver().ExerciseFullTableAtExpiry(true);
            new FormReceiver().ExerciseFullTableAtExpiry(false);
            new FormReceiver().ExerciseOutlines();
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.FormReceiver]::Run()
'PASS enemy form receive, spawn and transmogrify bind, sequence wrap, refresh, expiry, reset, terminal, pre-snapshot collision and retirement capacity'
'PASS full form table: live overflow, refreshed form and receive before/after two-second expiry sweep'
