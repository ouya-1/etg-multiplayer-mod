using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    class GameActor { }
    class PlayerController : GameActor { public List<PassiveItem> passiveItems = new List<PassiveItem>(); }
    class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance = true;
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class Gun { public GameActor CurrentOwner; public int PickupObjectId; }
    class CompatPickupWireMap
    {
        readonly Gun approved = new Gun { PickupObjectId = 8 };
        public Gun ShadowGun(int id) { return id == approved.PickupObjectId ? approved : null; }
    }
    class Projectile
    {
        public GameActor Owner;
        public Gun PossibleSourceGun;
        public bool CanTransmogrify, AppliesCharm, AppliesCheese, AppliesFreeze, AppliesStun, AppliesPoison, AppliesFire;
        public List<object> statusEffectsToApply = new List<object>();
        public TComponent GetComponent<TComponent>() where TComponent : class { return null; }
    }
    class DevolverModifier { }
    class GameActorFreezeEffect { }
    class GameActorHealthEffect { }
    class GameActorFireEffect : GameActorHealthEffect { }
    class PassiveItem { }
    class BulletStatusEffectItem : PassiveItem { public bool AppliesFreeze, AppliesDamageOverTime, AppliesFire, AppliesTransmog; }
    class ChaosBulletsItem : PassiveItem { public float FreezeModifierWeight, PoisonModifierWeight, BurnModifierWeight, TransmogrifyModifierWeight; }
    class PunchoutGunController { }
    class KillSynergyCollision { }
    enum PeerHandle { Host }
    static class Time { public static float unscaledTime = 1; }
    struct Vector2 { }
    class PixelCollider { }
    class SpeculativeRigidbody { }
    abstract class BeamController
    {
        public GameActor Owner;
        public Gun Gun;
        public Projectile projectile;
        public Action Body;
    }
    class BasicBeamController : BeamController
    {
        public void FrameUpdate() { Body(); }
        public List<SpeculativeRigidbody> HandleBeamFrame(Vector2 start, Vector2 end, bool wall, bool hits, bool reflect,
            ref PixelCollider collider, SpeculativeRigidbody[] bodies) { Body(); return null; }
    }
    class RaidenBeamController : BeamController { public void HandleBeamFrame(Vector2 start, Vector2 end, bool wall) { Body(); } }
    class ReverseBeamController : BeamController { public void HandleBeamFrame(Vector2 start, Vector2 end, bool wall) { Body(); } }
    class OptionalBeamController : BeamController
    {
        public void Update() { }
        public void LateUpdatePosition() { }
    }

    partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        readonly PlayerController shadow = new PlayerController();
        bool IsClient = true, sessionStarted = true, hosting, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        readonly Dictionary<uint, PendingEnemyHit> pendingEnemyHits = new Dictionary<uint, PendingEnemyHit>();
        readonly List<HitTicket> initialHitOrder = new List<HitTicket>();
        readonly Dictionary<byte[],int> sent = new Dictionary<byte[],int>();
        bool dispatchingHits;
        byte[] hitSend68, hitSend72;
        ulong hitGeneration = 1;
        uint sessionEpoch = 2;
        byte mySlot = 3;
        int myFloor = 4;
        Guid wireSessionId = Guid.NewGuid();
        PeerHandle manualPeer = PeerHandle.Host;
        bool IsWorldSessionEnvelopeReady() { return true; }
        uint LocalOriginBinding() { return 15; }
        class FreezeHitAction { public int kind; }
        byte[] BuildFreezeHitPacket(DevolverHit hit, byte kind) { throw new Exception("Unexpected freeze extension"); }
        byte[] WrapWorldPacket(byte[] packet) { throw new Exception("Unexpected rewrap"); }
        void RetireIfCurrent(HitTicket ticket) { throw new Exception("Unexpected retirement"); }
        void SendTo(byte[] packet, PeerHandle peer) { sent[packet]++; }

        static void Check(bool valid, string reason) { if (!valid) throw new Exception(reason); }

        PendingEnemyHit Hold()
        {
            var hit = new PendingEnemyHit(-1) {
                sequence = (uint)pendingEnemyHits.Count + 1, generation = hitGeneration, lease = 1, live = true, held = true,
                epoch = sessionEpoch, slot = mySlot, floor = myFloor, session = wireSessionId, peer = manualPeer,
                origin = LocalOriginBinding(), expires = 10, packet = new byte[32] };
            pendingEnemyHits.Add(hit.sequence, hit);
            sent.Add(hit.packet, 0);
            Check(HoldDevolverHit(42, hit.packet, new HitTicket(hit)), "Hit not held by beam");
            return hit;
        }

        void Exercise(MethodInfo method, Type controller, bool local, bool allow, bool hits, bool capture, bool fail, bool nest)
        {
            var beam = (BeamController)Activator.CreateInstance(controller);
            beam.Owner = local ? GameManager.Instance.PrimaryPlayer : shadow;
            beam.Gun = new Gun { CurrentOwner = beam.Owner, PickupObjectId = allow ? 8 : 9 };
            beam.projectile = new Projectile { Owner = beam.Owner, AppliesFreeze = capture };
            int targets = clientProjectileRoomTargetsDepth, effects = shadowEffectDepth;
            DevolverScope prior = devolverScope;
            bool frame = method.GetParameters().Length == 1;
            bool basic = controller == typeof(BasicBeamController);
            bool runs = local || allow, holds = frame && local && capture;
            int entered = 0;
            PendingEnemyHit held = null;
            var sentinel = new InvalidOperationException("original failed");
            beam.Body = delegate {
                entered++;
                Check(clientProjectileRoomTargetsDepth == targets + (!frame && local && (!basic || hits) ? 1 : 0), "Wrong target depth");
                Check(shadowEffectDepth == (local ? effects : 1), "Wrong shadow depth");
                if (holds)
                {
                    Check(devolverScope != null && devolverScope != prior && devolverScope.previous == prior
                        && devolverScope.projectile == beam.projectile && devolverScope.beam, "Wrong Devolver owner");
                    held = Hold();
                }
                else Check(devolverScope == prior, "Unexpected Devolver entry");
                if (nest)
                {
                    Exercise(method, controller, true, false, true, true, true, false);
                    Exercise(method, controller, false, true, true, false, true, false);
                    Exercise(method, controller, false, false, true, false, false, false);
                    if (held != null) Check(held.held && sent[held.packet] == 0, "Inner call settled outer hit");
                }
                if (fail) throw sentinel;
            };
            object[] args = frame ? new object[] { beam } : basic
                ? new object[] { beam, new Vector2(), new Vector2(), false, hits, false, null, null }
                : new object[] { beam, new Vector2(), new Vector2(), false };
            bool threw = false;
            try { method.Invoke(null, args); }
            catch (TargetInvocationException error)
            {
                if (error.InnerException != sentinel) throw;
                threw = true;
            }
            Check(entered == (runs ? 1 : 0) && threw == (runs && fail), "Original suppression or exception changed");
            Check(targets == clientProjectileRoomTargetsDepth && effects == shadowEffectDepth, "Leaked target/shadow depth");
            Check(devolverScope == prior, "Leaked Devolver scope");
            if (holds) Check(held != null && !held.held && sent[held.packet] == 1, "Held hit must settle once");
        }

        class Installer
        {
            public readonly List<MethodInfo> attempts = new List<MethodInfo>();
            public int failFirst;
            public void Patch(MethodInfo target, HarmonyMethod prefix, HarmonyMethod finalizer)
            {
                if (prefix.method != typeof(ShadowBeamHooks).GetMethod("ShadowBeamEffectEnter")
                    || finalizer.method != typeof(ShadowBeamHooks).GetMethod("ShadowBeamEffectExit"))
                    throw new Exception("Wrong beam hook");
                attempts.Add(target);
                if (attempts.Count <= failFirst) throw new Exception("install fault: " + attempts.Count);
            }
        }
        readonly List<string> failures = new List<string>();
        void LogCritical(string message) { failures.Add(message); }

        internal static void RunBeamCases()
        {
            var plugin = Instance = new EtgMultiplayerPlugin();
            shadowPlayerSet.Add(plugin.shadow);
            foreach (int failed in new[] { 1, 4, 6 })
            {
                plugin.failures.Clear();
                var installer = new Installer { failFirst = failed };
                int installed = plugin.InstallBeams(installer);
                Check(installed == 6 - failed && installer.attempts.Count == 6 && new HashSet<MethodInfo>(installer.attempts).Count == 6,
                    "A failed target stopped subsequent installs or caused retries");
                Check(plugin.failures.Count == Math.Min(failed, 4), "Wrong number of failure samples or summaries");
                for (int index = 0; index < Math.Min(failed, 3); index++)
                {
                    MethodInfo target = installer.attempts[index];
                    string sample = plugin.failures[index];
                    Check(sample.Contains("prefix/finalizer") && sample.Contains(target.DeclaringType.FullName + "." + target.Name)
                        && sample.Contains("install fault: " + (index + 1)), "Missing failed target or wrong sample order");
                }
                if (failed > 3) Check(plugin.failures[3].Contains("failures: " + failed) && !plugin.failures[3].Contains("install fault:"),
                    "Failure summary must count all failures without a fourth sample");
                Console.WriteLine("PASS projected installs: first {0} failed, {1} later installed, {2} samples", failed, installed, Math.Min(failed, 3));
            }
            foreach (bool shadowFirst in new[] { false, true })
            foreach (Type controller in new[] { typeof(BasicBeamController), typeof(RaidenBeamController), typeof(ReverseBeamController) })
            foreach (MethodInfo original in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                MethodInfo method = BeamScopeHarmonyTests.Compose(original, typeof(EtgMultiplayerPlugin), shadowFirst, true);
                foreach (bool prior in new[] { false, true })
                {
                    plugin.devolverScope = prior ? new DevolverScope() : null;
                    plugin.Exercise(method, controller, true, false, true, true, false, true);
                    plugin.Exercise(method, controller, true, false, false, false, false, false);
                    plugin.Exercise(method, controller, true, false, true, true, true, true);
                    plugin.Exercise(method, controller, false, true, true, false, false, true);
                    plugin.Exercise(method, controller, false, true, true, false, true, false);
                    plugin.Exercise(method, controller, false, false, true, false, true, false);
                }
            }
            Check(plugin.sent.Count > 0 && plugin.initialHitOrder.Count == 0, "No hits or unflushed sends");
            foreach (int count in plugin.sent.Values) Check(count == 1, "Late duplicate dispatch");
            Console.WriteLine("PASS projected HarmonyX: owners, misses, suppression, nesting, exceptions, prior/null, {0} single sends, install isolation", plugin.sent.Count);
        }
    }
}
