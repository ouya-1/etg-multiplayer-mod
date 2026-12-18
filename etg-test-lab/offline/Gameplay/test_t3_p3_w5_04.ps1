#requires -Version 7.0
# #2882: exercise the actual Harmony entry point and decision rule without game assemblies.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$hook = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Environment/EtgMultiplayerTorchHooks.cs'))
$rules = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs'))
$install = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerMasterySceneHooks.cs'))
$registration = 'MethodInfo torchBeam = AccessTools.Method(typeof(TorchController), "BeamCollision", new Type[] { typeof(Projectile) }); if (torchBeam != null) { harmony.Patch(torchBeam, prefix: new HarmonyMethod(hooks, "TorchBeamCollisionPrefix")); }'
if (!(($install -replace '\s+',' ').Contains($registration))) { throw 'Torch registration target, guard or handler changed.' }

$fixture = @'
namespace Dungeonator { }
namespace UnityEngine
{
    public class Object
    {
        internal readonly string Tag;
        internal bool Destroyed;
        internal static string Trace;
        protected Object(string tag) { Tag = tag; }
        public static bool operator ==(Object x, Object y)
        {
            Object observed = x ?? y;
            Trace += ReferenceEquals(observed, null) ? "-" : observed.Tag;
            if (ReferenceEquals(x, null)) return ReferenceEquals(y, null) || y.Destroyed;
            if (ReferenceEquals(y, null)) return x.Destroyed;
            return ReferenceEquals(x, y);
        }
        public static bool operator !=(Object x, Object y) { return !(x == y); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
}
public sealed class TorchController : UnityEngine.Object { public TorchController() : base("T") {} }
public sealed class Projectile : UnityEngine.Object { public Projectile() : base("P") {} }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : UnityEngine.Object
    {
        public static EtgMultiplayerPlugin Instance;
        private bool active;
        private bool sessionStarted { get { Trace += "S"; return active; } }
        private static TorchController sentTorch;
        private static Projectile sentProjectile;
        public static void SubmitTorchCollision(TorchController torch, Projectile projectile, bool triggerHit = false)
        {
            Trace += triggerHit ? "!" : "C";
            sentTorch = torch; sentProjectile = projectile;
        }
        private EtgMultiplayerPlugin() : base("I") { }
        public static int Run()
        {
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.DeclaredOnly;
            var prefix = typeof(EtgMultiplayerPlugin).GetMethod("TorchBeamCollisionPrefix", flags);
            var args = prefix.GetParameters();
            if (!prefix.IsPrivate || prefix.ReturnType != typeof(bool) || args.Length != 2 ||
                args[0].Name != "__instance" || args[0].ParameterType != typeof(TorchController) ||
                args[1].Name != "__0" || args[1].ParameterType != typeof(Projectile))
                throw new System.Exception("Harmony signature mismatch");
            var helper = typeof(TorchBeamCollision);
            if (helper.IsNested || !helper.IsNotPublic || !helper.IsSealed || !helper.IsAbstract)
                throw new System.Exception("Expected a namespace-level internal static collision helper");
            int cases = 0;
            for (int i = 0; i < 3; i++)
            for (int t = 0; t < 3; t++)
            for (int p = 0; p < 3; p++)
            for (int s = 0; s < 2; s++)
            {
                // 0 = CLR null, 1 = live, 2 = destroyed (Unity compares it equal to null).
                Instance = i == 0 ? null : new EtgMultiplayerPlugin { Destroyed = i == 2, active = s == 1 };
                TorchController torch = t == 0 ? null : new TorchController { Destroyed = t == 2 };
                Projectile projectile = p == 0 ? null : new Projectile { Destroyed = p == 2 };
                bool submit = i == 1 && t == 1 && p == 1 && s == 1;
                string order = i == 0 ? "-" : "I";
                if (i == 1) order += t == 0 ? "-" : "T";
                if (i == 1 && t == 1) order += p == 0 ? "S-" : "SP";
                if (submit) order += "C";
                Trace = ""; sentTorch = null; sentProjectile = null;
                bool runOriginal = TorchBeamCollisionPrefix(torch, projectile);
                if (runOriginal == submit || Trace != order ||
                    !ReferenceEquals(sentTorch, submit ? torch : null) ||
                    !ReferenceEquals(sentProjectile, submit ? projectile : null))
                    throw new System.Exception("torch case " + cases + ": trace=" + Trace + " expected=" + order);
                cases++;
            }
            return cases;
        }
    }
}
'@
Add-Type -TypeDefinition ($hook + [Environment]::NewLine + $rules + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"W5-04 PASS: $count torch prefix cases; Harmony signature/registration, Unity-null short circuit, session read, submit identity/mode and original-call result."
