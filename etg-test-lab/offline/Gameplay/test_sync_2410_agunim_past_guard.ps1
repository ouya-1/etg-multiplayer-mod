#requires -Version 7.0
# Exercise the real Past hooks, removal dispatch, generic boss replay and watchdog without Unity.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$past = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerPastScene.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'))
$boss = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerBossDeath.cs'))
$hostBoss = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMeduziCorpse.cs'))
$effects = [IO.File]::ReadAllText((Join-Path $src 'Presentation/EtgMultiplayerCompatProjectileImpactVfx.cs'))
$admission = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerCompanionAdmission.cs'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$names = 'PastSceneDeathTypes','PastSceneDeathFields','PastSceneBody','pastSceneBodies','pastSceneEndedBodies',
    'pastSceneVfxPrefabs','pastSceneActive','CanStreamPastSceneDeath','PastSceneDeathPrefix',
    'PastSceneAgunimDeathPostfix','PastSceneAgunimDirectorPrefix','PastSceneClientDirectorPrefix',
    'TryRetainPastSceneTerminal','ReleasePastSceneBody'
function Get-SliceMembers($source, $owner, [string[]]$names, [string[]]$unexpected = @()) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $type = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    })
    if ($type.Count -ne 1) { throw "Expected one owner: $owner" }
    foreach ($name in $names) {
        $matches = @($type[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $name -cin @($_.Declaration.Variables.Identifier.ValueText)
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($matches.Count -ne 1) { throw "Expected one member: $owner.$name" }
        $node = $matches[0]
        # Unrelated specialized cutscenes had throwing stand-ins in the original fixture, too.
        if ($name -cin $unexpected) {
            $node.ToString().Substring(0, $node.Body.SpanStart - $node.SpanStart) + '{ throw new InvalidOperationException("Unexpected cutscene"); }'
        } else { $node.ToFullString() }
    }
}
$members = @(Get-SliceMembers $past 'EtgMultiplayerPlugin' $names)
$members += @(Get-SliceMembers $hostBoss 'EtgMultiplayerPlugin' @('DeathFlagsBoss','HasManualDeathShow',
    'bossDeathShows','ReplayBossDeathShow','RetireBossBody','BossDeathNative','BossDeathState','bossDeathState','meduziCorpseTerminals'))
$unexpected = 'ReplayMeduziDeathShowRoutine','ReplayRatBurrowDeathShowRoutine','ReplayMechDeathShowRoutine'
$flowMembers = Get-SliceMembers $boss 'BossDeathPresentationFlow' (@('INative','HasManualDeathShow','Replay',
    'ReplayMeduziDeathShow','RefuseBossDeathDirector','DeathDirectorUnsafeOnReplica','BossShowDeadlineSeconds','WatchBossDeathShow') + $unexpected) $unexpected
$fxMembers = Get-SliceMembers $effects 'DeathFxPort' @('owner','DeathFxPort','BeginPlayback')
$dispatch = [regex]::Match($mod, '(?ms)^ +if \(\(flags & CompanionAdmission\.DeathFlagsSilentRetire\) != 0\)\s*\{.*?^ +bool streamedDeath = .*?;').Value
$silent = [regex]::Match($admission, 'public const byte DeathFlagsSilentRetire = ActorPacketWire\.DeathFlagsSilentRetire;').Value
$presentation = [regex]::Match($mod, '(?ms)^ +if \(!streamedDeath && \(flags & DeathFlagsBoss\).*?^ +else if \(!streamedDeath\) QueueEnemyDeathVisuals\(st, descriptor\);').Value
if (!$dispatch -or !$silent -or !$presentation) { throw 'Enemy removal dispatch missing' }
if ($past -notmatch '(?s)"OnBossDeath"\),\s*prefix: [^;]+"PastSceneDeathPrefix"\),\s*postfix: name == "AgunimDeathController"[^;]+"PastSceneAgunimDeathPostfix"' -or
    $past -notmatch '"HandleAgunimDeath"\),\s*prefix: [^;]+"PastSceneAgunimDirectorPrefix"') { throw 'Agunim hooks missing' }

$code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
    static class Time { public const float unscaledTime = 1f; }
    static class BraveTime { public static float DeltaTime = 1f / 60f; }
    struct Vector2 { public static readonly Vector2 up = new Vector2(); }
    // The watchdog retains the root separately from the actor. Model Unity's destroyed == null.
    class Object {
        public int destroyed;
        public static void Destroy(Object obj) { obj.destroyed++; }
        public static bool operator ==(Object a, Object b) {
            if (ReferenceEquals(a, null)) return ReferenceEquals(b, null) || b.destroyed != 0;
            return ReferenceEquals(b, null) ? a.destroyed != 0 : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    class GameObject : Object {
        public bool active = true;
        public int GetInstanceID() { return 101; }
        public void SetActive(bool value) { active = value; }
        public T GetComponent<T>() where T : class { return null; }
    }
    class Component {
        public AIActor actor;
        public T GetComponent<T>() where T : class { return typeof(T) == typeof(HealthHaver) ? actor.healthHaver as T : actor as T; }
    }
    class MonoBehaviour : Component {}
    class HealthHaver {
        public GameObject gameObject;
        public bool ManualDeathHandling;
        public event Action<Vector2> OnDeath;
        public bool HasListener { get { return OnDeath != null; } }
        public void Complete() { if (OnDeath != null) OnDeath(Vector2.up); }
    }
    class Renderer { public bool enabled = true; }
    class SpeculativeRigidbody { public bool enabled = true; }
    class AgunimDeathController : Component {
        public int nativeCalls;
        // The generic production replay invokes this method by reflection. Stand in for Harmony.
        private void OnBossDeath(Vector2 dir) {
            if (EtgMultiplayer.EtgMultiplayerPlugin.PastSceneDeathPrefix(this)) nativeCalls++;
            EtgMultiplayer.EtgMultiplayerPlugin.PastSceneAgunimDeathPostfix(this);
        }
        public void NextFrame() {
            if (nativeCalls == 0) return;
            // Native starts two HandlePostDeathExplosionCRs. persistsOnDeath keeps the root alive.
            actor.healthHaver.Complete();
            actor.healthHaver.Complete();
            Object.Destroy(actor);
        }
    }
    class LichDeathController : Component { public GameObject HellDragVFX = null; }
    class HellDraggerArbitrary { public GameObject HellDragVFX = null; }
    class AIActor : Object {
        public GameObject gameObject = new GameObject();
        public HealthHaver healthHaver;
        public AIActor() { healthHaver = new HealthHaver { gameObject = gameObject }; }
        public T[] GetComponents<T>() where T : class { return new[] { controller as T }; }
        public void StartCoroutine(IEnumerator routine) { throw new InvalidOperationException(); }
        public Renderer renderer = new Renderer();
        public SpeculativeRigidbody body = new SpeculativeRigidbody();
        public Component controller;
        public Component GetComponent(string name) { return controller.GetType().Name == name ? controller : null; }
        public T[] GetComponentsInChildren<T>(bool all) { return new T[] { (T)(typeof(T) == typeof(Renderer) ? (object)renderer : body) }; }
    }
}
namespace EtgMultiplayer {
    static class CompanionAdmission { $silent }
    static class BossDeathPresentationFlow { $($flowMembers -join [Environment]::NewLine) }
    class EtgMultiplayerPlugin {
        struct DeathFxPort { $($fxMembers -join [Environment]::NewLine) }
        $($members -join [Environment]::NewLine)
        class FloorDescriptor { public string scene; }
        class Replica { public Replica rootPlayback { get { return null; } } public void Restore() {} }
        class EnemyState { public AIActor actor; public Replica replica = null; public string guid = "Agunim"; public ushort wireId = 53; }
        class EnemyDeathPlayback { public GameObject body; public IEnumerator routine; }
        class HelicopterDeathLease { public AIActor Actor = null; }
        readonly Dictionary<int, HelicopterDeathLease> helicopterDeaths = new Dictionary<int, HelicopterDeathLease>();
        readonly Dictionary<int, EnemyDeathPlayback> activeEnemyDeaths = new Dictionary<int, EnemyDeathPlayback>();
        static EtgMultiplayerPlugin Instance;
        bool IsClient, sessionStarted = true, pastSceneApplyingControl;
        int hostFloorCounter = 1, registrations, silentCalls, ordinaryCalls, graceCalls;
        FloorDescriptor currentFloorDescriptor;
        readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        bool TryFindEnemyActor(AIActor actor, out int id) { id = 53; return true; }
        void LogBoth(string message) {}
        void RegisterPastSceneObject(GameObject root, string name) { if (name == "body/53") registrations++; }
        void SilentRetireCompanionReplica(int id, EnemyState st, bool had) { silentCalls++; }
        bool TryRetainDemonWallDeath(int id, EnemyState st) { return false; }
        void DropBossChildren(int id, bool drop) {}
        bool TryBeginBashelliskDeathView(int id, AIActor actor) { return false; }
        bool TryRetainStreamedBossTerminal(int id, AIActor actor, byte flags) { return false; }

        void BeginCorpseGrace(int id, EnemyState st) { graceCalls++; }
        void QueueEnemyDeathVisuals(EnemyState st, int descriptor) { ordinaryCalls++; }
        void StartCoroutine(IEnumerator routine) { routine.MoveNext(); }
        void ObserveOldKingReplay(EnemyState st) {}
        void ObserveOldKingRetireEntry(int token) {}
        void ObserveOldKingRetired(int token, RetiringVisualReason reason) {}
        void DropBossActorVisual(int id) {}
        int EnemyIdOfInstance(int token) { return 53; }
        void LogBulletKingNativeShow(int token, RetiringVisualReason reason) {}
        void PrepareBulletKingNativeDeathShow(AIActor a, Component c, EnemyState st) {}
        void ReplayGunonDeathShow(AIActor a, Component c, int t) { throw new InvalidOperationException(); }
        void ReplayGuideDeathShow(AIActor a, Component c, int t) { throw new InvalidOperationException(); }
        void ReplayConvictDeathShow(AIActor a, Component c, int t) { throw new InvalidOperationException(); }
        void ReplayHelicopterDeathShow(AIActor a, Component c, int t) { throw new InvalidOperationException(); }

        bool Streamed(AIActor actor, byte flags, bool haveDescriptor = true) {
            int id = 53, descriptor = 0;
            var st = new EnemyState { actor = actor };
            bool hadState = true;
            do {
                $dispatch
                $presentation
                return streamedDeath;
            } while (false);
            return false;
        }
        static int checks, failures;
        static void Check(bool ok, string label) {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }
        static void Run(string scene, Component controller, bool keep, bool alreadyActive, bool endFirst) {
            string label = (scene ?? "<no descriptor>") + " " + controller.GetType().Name;
            var floor = scene == null ? null : new FloorDescriptor { scene = scene };
            var actor = controller.actor = new AIActor { controller = controller };
            var host = Instance = new EtgMultiplayerPlugin { currentFloorDescriptor = floor };
            Check(PastSceneDeathPrefix(controller), label + " native host death");
            Check(host.pastSceneActive == keep && host.registrations == (keep ? 1 : 0)
                && host.pastSceneBodies.ContainsKey(53) == keep, label + " host capture");
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, currentFloorDescriptor = floor, pastSceneActive = alreadyActive };
            Check(PastSceneDeathPrefix(controller) == !keep, label + " client native callback");
            Check(client.Streamed(actor, 0) == keep && client.ordinaryCalls == (keep ? 0 : 1)
                && client.bossDeathShows == 0, label + " ordinary death route");
            if (!keep) Check(!client.Streamed(new AIActor { controller = controller }, 0, false)
                && client.graceCalls == 1 && client.ordinaryCalls == 1, label + " missing descriptor grace");
            Check(client.pastSceneActive == (alreadyActive || keep) && client.pastSceneBodies.ContainsKey(53) == keep
                && client.retiringVisuals.Active == (keep ? 1 : 0), label + " ownership");
            Check(actor.gameObject.active == !keep && actor.renderer.enabled == !keep && actor.body.enabled == !keep, label + " visual and physics");
            client.ReleasePastSceneBody(53, RetiringVisualReason.ClipDone);
            Check(client.retiringVisuals.Active == 0 && actor.gameObject.destroyed == (keep ? 1 : 0), label + " release");
            if (endFirst) {
                client.pastSceneEndedBodies.Add(53);
                Check(client.Streamed(new AIActor { controller = controller }, DeathFlagsBoss) && client.retiringVisuals.Disposed == 2
                    && client.pastSceneBodies.Count == 0, label + " END before boss terminal");
            }
            var silentClient = Instance = new EtgMultiplayerPlugin { IsClient = true, currentFloorDescriptor = floor };
            Check(!silentClient.Streamed(new AIActor { controller = controller }, CompanionAdmission.DeathFlagsSilentRetire)
                && silentClient.silentCalls == 1 && !silentClient.pastSceneActive && silentClient.retiringVisuals.Begun == 0, label + " silent bypass");
            if (controller is AgunimDeathController) RunBoss(floor, keep, alreadyActive, label + " DeathFlagsBoss=1");
        }
        static void RunBoss(FloorDescriptor floor, bool keep, bool alreadyActive, string label) {
            var controller = new AgunimDeathController();
            var actor = controller.actor = new AIActor { controller = controller };
            GameObject root = actor.gameObject;
            int token = root.GetInstanceID();
            Instance = new EtgMultiplayerPlugin { currentFloorDescriptor = floor };
            actor.healthHaver.ManualDeathHandling = true;
            Check(HasManualDeathShow(actor) && PastSceneAgunimDirectorPrefix(), label + " host manual show");
            PastSceneAgunimDeathPostfix(controller);
            Check(!actor.healthHaver.HasListener, label + " no host cleanup hook");

            actor.healthHaver.ManualDeathHandling = false;
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, currentFloorDescriptor = floor, pastSceneActive = alreadyActive };
            client.sessionStarted = false;
            PastSceneAgunimDeathPostfix(controller);
            Check(PastSceneDeathPrefix(controller) && PastSceneAgunimDirectorPrefix() && !actor.healthHaver.HasListener,
                label + " offline native callbacks untouched");
            client.sessionStarted = true;
            Check(PastSceneAgunimDirectorPrefix() == !keep && !PastSceneClientDirectorPrefix(), label + " only Agunim director scoped");
            client.pastSceneApplyingControl = true;
            Check(PastSceneAgunimDirectorPrefix(), label + " authoritative control allowed");
            client.pastSceneApplyingControl = false;
            Check(client.Streamed(actor, DeathFlagsBoss, false) == keep && client.ordinaryCalls == 0
                && client.graceCalls == 0 && client.silentCalls == 0, label + " dispatch");
            Check(client.pastSceneActive == (alreadyActive || keep) && client.pastSceneBodies.ContainsKey(53) == keep
                && client.retiringVisuals.Active == 1 && actor.gameObject.destroyed == 0, label + " sole owner before completion");
            if (keep) {
                // A Harmony postfix also runs when the client prefix skips the native method.
                PastSceneAgunimDeathPostfix(controller);
                Check(client.bossDeathShows == 0 && controller.nativeCalls == 0 && client.activeEnemyDeaths.Count == 0
                    && !actor.healthHaver.HasListener && !actor.gameObject.active && !actor.renderer.enabled
                    && !actor.body.enabled, label + " Bullet Past owns body until END");
                client.ReleasePastSceneBody(53, RetiringVisualReason.ClipDone);
            } else {
                Check(client.bossDeathShows == 1 && controller.nativeCalls == 1 && actor.healthHaver.ManualDeathHandling
                    && client.activeEnemyDeaths.Count == 1 && actor.healthHaver.HasListener, label + " generic native entry");
                controller.NextFrame();
                Check(root.destroyed == 1 && !actor.healthHaver.HasListener, label + " one root release on native completion");
                EnemyDeathPlayback playback;
                int frames = 0;
                if (client.activeEnemyDeaths.TryGetValue(token, out playback))
                    while (playback.routine.MoveNext()) frames++;
                Check(frames == 0 && client.activeEnemyDeaths.Count == 0, label + " no extra wait after completion");
            }
            Check(root.destroyed == 1 && client.pastSceneBodies.Count == 0 && client.retiringVisuals.Active == 0
                && client.retiringVisuals.Count(RetiringVisualReason.ClipDone) == 1 && client.retiringVisuals.Mismatches == 0
                && client.retiringVisuals.Count(RetiringVisualReason.Timeout) == 0, label + " ClipDone, never timeout");
        }
        static void Watchdog(bool replaceOwner) {
            var controller = new AgunimDeathController();
            var actor = controller.actor = new AIActor { controller = controller };
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, currentFloorDescriptor = new FloorDescriptor { scene = "tt_castle" } };
            int token = actor.gameObject.GetInstanceID();
            BraveTime.DeltaTime = 0.5f;
            Check(!client.Streamed(actor, DeathFlagsBoss, false) && controller.nativeCalls == 1, "watchdog starts generic replay");
            var routine = client.activeEnemyDeaths[token].routine;
            if (replaceOwner) {
                var successor = new EnemyDeathPlayback { body = new GameObject() };
                client.activeEnemyDeaths[token] = successor;
                EnemyDeathPlayback current;
                Check(!routine.MoveNext() && client.activeEnemyDeaths.TryGetValue(token, out current) && current == successor && successor.body.destroyed == 0
                    && actor.gameObject.destroyed == 0 && client.retiringVisuals.Disposed == 0, "stale watchdog cannot retire a reused token");
                return;
            }
            for (int tick = 1; tick < 12; tick++)
                Check(routine.MoveNext() && actor.gameObject.destroyed == 0 && client.retiringVisuals.Active == 1, "no early watchdog release");
            Check(!routine.MoveNext() && actor.gameObject.destroyed == 1 && client.activeEnemyDeaths.Count == 0
                && client.retiringVisuals.Active == 0 && client.retiringVisuals.Count(RetiringVisualReason.Timeout) == 1
                && client.retiringVisuals.Disposed == 1 && client.retiringVisuals.Mismatches == 0, "stalled replay retires once at six seconds");
        }
        public static int Main() {
            Check(DeathFlagsBoss == 1, "boss terminal flag");
            foreach (string scene in new[] { "tt_castle", "tt_bossrush", "fs_robot", "", null })
                Run(scene, new AgunimDeathController(), false, scene == "fs_robot", false);
            Run("fs_bullet", new AgunimDeathController(), true, false, true);
            Run("FS_BULLET", new AgunimDeathController(), true, true, false);
            Run("tt_bullethell", new LichDeathController(), true, false, false);
            Watchdog(false);
            Watchdog(true);
            Console.WriteLine("AGUNIM_PAST_GUARD checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
"@

$temp = Join-Path $env:TEMP ('etgm-agunim-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $slice = Join-Path $temp 'AgunimPast.cs'
    $exe = Join-Path $temp 'AgunimPast.exe'
    [IO.File]::WriteAllText($slice, $code)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" $slice (Join-Path $src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerRetiring.cs') (Join-Path $src 'Networking/EtgMultiplayerActorPacketWire.cs')
    if ($LASTEXITCODE) { throw 'Agunim Past slice compilation failed' }
    & $exe
    if ($LASTEXITCODE) { throw 'Agunim Past regression' }
} finally {
    [IO.File]::Delete($slice)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($temp)
}
