#requires -Version 7.2
# Run in a fresh pwsh process. Roslyn compiles the real trace and input postfix
# in memory. No game DLLs, file logger, package restore, or network.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
function Read-Source($name) {
    $files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter "$name.cs")
    if ($files.Count -ne 1) { throw "Expected one $name.cs, found $($files.Count)" }
    $item = $files[0]
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Link: $name" }
    [IO.File]::ReadAllText($item.FullName)
}
$trace = Read-Source EtgMultiplayerPunchoutTrace
$auth = Read-Source EtgMultiplayerMinigameAuthority
$wire = Read-Source EtgMultiplayerProtocol
foreach ($token in 'private const int MinigameActionCount = 7;', 'EndLocalPunchoutTrace("clear");',
    'EndLocalPunchoutTrace("reset");', 'EndLocalPunchoutTrace(outcome.ToString());',
    'ClearParallelPunchoutRuntime(true);', 'punchoutTraceHooksInstalled = true;') {
    if (!$auth.Contains($token)) { throw "Missing integration: $token" }
}
if ([regex]::Matches($auth,'BeginLocalPunchoutTrace\(\);').Count -ne 2) { throw 'Host/client entry' }
$mod = Read-Source EtgMultiplayerMod
if ($wire -cnotmatch '(?m)^\s*public const byte Revision = 255;\s*$' -or
    $wire -cnotmatch '(?m)^\s*public const int CompatibilityRevision = 412;\s*$' -or
    $mod -cnotmatch '(?m)^\s*public const string PluginVersion = "0\.412\.0";\s*$') {
    throw 'Expected wire 255, compatibility 412 and plugin 0.412.0'
}

# Roslyn's top-level equivalence compares the full signature (including ref), ignoring the body.
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($auth, $options)
$signature = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration(
    'public static void MinigamePunchoutInputPostfix(PunchoutPlayerController __instance, object[] __args, ref bool __result) {}', 0, $options)
$methods = @($tree.GetRoot().Members.Members.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.IsEquivalentTo($signature, $true)
})
if ($methods.Count -ne 1) { throw "Expected one MinigamePunchoutInputPostfix signature, found $($methods.Count)" }
$postfix = $methods[0].ToString()

$harness = @'
namespace HarmonyLib {
    public class Harmony { public void Patch(object m, HarmonyMethod postfix) {} }
    public class HarmonyMethod { public HarmonyMethod(Type t, string n) {} }
    public static class AccessTools { public static object Method(Type t, string n) { return null; } }
}
namespace UnityEngine {
    public static class Time { public static float timeScale = 1, unscaledDeltaTime; public static int frameCount; }
    public static class Application { public static bool isFocused = true; }
}
public class BraveTime { public static float DeltaTime = .01f; }
public class GameManager { public static bool HasInstance; public static GameManager Instance; public bool IsPaused; }
public class Clip { public string name; }
public class tk2dSpriteAnimator { public Clip CurrentClip; public int CurrentFrame; }
public class PunchoutGameActor {
    public class State {}
    public class BasicAttackState : State { public int DamageFrame = 3; }
    public float Health = 100;
    public State state;
    public tk2dSpriteAnimator spriteAnimator;
    public bool IsDead;
}
public class PunchoutPlayerController : PunchoutGameActor {
    public class PlayerPunchState : BasicAttackState {}
    public class PlayerSuperState : BasicAttackState {}
    public class PlayerBlockState : State { public PunchoutGameActor Actor; }
    public class WinState : State {}
    public int Stars;
    public float CurrentExhaust, InputBufferTime = .1f;
}
public class PunchoutAIActor : PunchoutGameActor {
    public class WinState : State {}
    public class EscapeState : State {}
    public class IntroState : State {}
    public class PhaseTransitionState : State {}
    public int Phase = 1;
}
public class PunchoutController {
    public PunchoutPlayerController Player = new PunchoutPlayerController();
    public PunchoutAIActor Opponent = new PunchoutAIActor();
    public static bool InTutorial;
}
namespace EtgMultiplayer {
    public enum MinigameOutcome { None, Won }
    public enum MinigameKind { Punchout }
    public class Stub {
        public int Slot, Round;
        public MinigameKind Kind;
        public bool IsController(byte slot) { return false; }
    }
    public partial class EtgMultiplayerPlugin {
        const int MinigameActionCount = 7;
        static EtgMultiplayerPlugin Instance;
        public byte mySlot = 3, minigameActionSlot, parallelPunchoutActiveSessionId = 5;
        public int minigameActionRound;
        public bool[] minigamePressed = new bool[7];
        public Stub reconnectWait = new Stub(), minigameAuthority = new Stub();
        public bool superhotApplied, sessionStarted = true, parallelPunchoutMode = true;
        public float superhotMultiplier;
        public MinigameOutcome parallelPunchoutPendingOutcome;
        public PunchoutController parallelPunchoutLocal = new PunchoutController();
        object fileLog;
        StringBuilder log = new StringBuilder();
        void WriteFileLog(string value, bool immediate) { log.AppendLine(value); }
        // INPUT_POSTFIX
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
        void Expect(string token) { Check(log.ToString().Contains(token), token + " missing: " + log); }
        public static string Run2366() {
            Instance = new EtgMultiplayerPlugin();
            return Instance.Test();
        }
        string Test() {
            var g = parallelPunchoutLocal;
            var p = g.Player;
            float[] ages = { 1,1,1,1,1,1,1,0 };
            punchoutTraceHooksInstalled = true;
            BeginLocalPunchoutTrace();
            Check(localPunchoutTrace == null, "disabled trace");
            fileLog = new object();
            BeginLocalPunchoutTrace();
            Expect("slot=3 sid=5 enter");
            Time.frameCount = 1;
            Time.unscaledDeltaTime = .05f;
            bool result = true;
            foreach (object[] a in new object[][] { null, new object[0], new object[]{-1}, new object[]{32}, new object[]{4} })
                MinigamePunchoutInputPostfix(p, a, ref result);
            Check(result && localPunchoutTrace.raw == 16, "authority or bit bounds");
            ages[4] = .02f;
            ages[6] = .04f;
            PunchoutBufferPostfix(p, ages);
            ages[4] = 1;
            PunchoutFramePostfix(g);
            Time.frameCount++;
            Time.unscaledDeltaTime = .075f;
            ages[6] = .1f;
            PunchoutBufferPostfix(p, ages);
            PunchoutFramePostfix(g);
            localPunchoutTrace.Flush();
            Expect("stage=fight phase=1 first=1 frames=2 wallMs=125 braveMs=20 over50=1 maxMs=75");
            Expect("polls=5 raw=16 ready=80 used=16 left=64");
            Expect("expired=64");
            Expect("ageMs=4:20,6:40,");
            Expect("peak=[f=2]");
            log.Length = 0;
            Time.unscaledDeltaTime = .01f;
            for (int i=0; i<11; ++i) {
                Time.frameCount++;
                MinigamePunchoutInputPostfix(p, new object[]{6}, ref result);
                PunchoutBufferPostfix(p, ages);
                PunchoutFramePostfix(g);
            }
            EndLocalPunchoutTrace("clear");
            Expect("omitted=3");
            Check(log.ToString().Split(new string[]{" [f="}, StringSplitOptions.None).Length == 9, "bounded details");
            int size = log.Length;
            PunchoutFramePostfix(g);
            EndLocalPunchoutTrace("reset");
            Check(size == log.Length && localPunchoutTrace == null, "idempotent exit");
            log.Length = 0;
            parallelPunchoutActiveSessionId++;
            BeginLocalPunchoutTrace();
            PunchoutFramePostfix(g);
            PunchoutBufferPostfix(p, null);
            PunchoutFramePostfix(g);
            PunchoutBufferPostfix(p, new float[6]);
            PunchoutFramePostfix(g);
            PunchoutBufferPostfix(p, ages);
            Time.frameCount++;
            Time.unscaledDeltaTime = .09f;
            PunchoutFramePostfix(g);
            BeginLocalPunchoutTrace();
            Expect("sid=6");
            // The first valid sample transitions into fight and flushes pre-input timing.
            Expect("frames=3 wallMs=30 braveMs=30 over50=0");
            Expect("frames=1 wallMs=90 braveMs=10 over50=1 maxMs=90");
            Expect("noInput");
            Expect("reason=replace");
            Check(!log.ToString().Contains("raw="), "stale input");

            // Keep the same attack so a leaked hit check would appear in the next detail.
            var attack = new PunchoutPlayerController.PlayerPunchState();
            var block = new PunchoutPlayerController.PlayerBlockState { Actor = p };
            p.state = attack;
            float[] abandoned = { 1,1,1,1,.02f,1,1 };
            foreach (bool withPoll in new bool[] { true, false }) {
                log.Length = 0;
                Time.frameCount++;
                result = true;
                MinigamePunchoutInputPostfix(p, new object[]{4}, ref result);
                PunchoutBufferPostfix(p, abandoned);
                PunchoutCheckPostfix(attack, true);
                PunchoutBlockPostfix(block);
                var trace = localPunchoutTrace;
                Check(trace.polls == 1 && trace.raw == 16 && trace.canHit == true && trace.bonk,
                    "missing input or hit evidence in abandoned frame");

                // Skip FinishFrame. The replacement sample must work even without a poll.
                Time.frameCount++;
                if (withPoll) {
                    MinigamePunchoutInputPostfix(p, new object[]{5}, ref result);
                    Check(result && trace.polls == 1 && trace.raw == 32 && !trace.canHit.HasValue && !trace.bonk,
                        "stale evidence at first replacement poll");
                }
                Time.unscaledDeltaTime = .075f; // Force a peak detail even for a quiet replacement.
                PunchoutBufferPostfix(p, ages);
                PunchoutFramePostfix(g);
                trace.Flush();
                Expect("first=" + Time.frameCount + " frames=1 ");
                Expect((withPoll ? "polls=1 raw=32" : "polls=0 raw=0")
                    + " ready=0 used=0 left=0 expired=0 ageMs= canHit=- bonk=False ");
            }
            p.state = null;
            Time.unscaledDeltaTime = .016f;
            object[] button = { 0 };
            result = false;
            long bytes = 0;
            // Measure only quiet stub ticks with reused arguments. Each 768 ms batch
            // ends before auto-flush; summary formatting and logging are outside the counter.
            for (int batch=0; batch<101; ++batch) {
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i=0; i<48; ++i) {
                    Time.frameCount++;
                    MinigamePunchoutInputPostfix(p, button, ref result);
                    PunchoutBufferPostfix(p, ages);
                    PunchoutFramePostfix(g);
                }
                if (batch != 0) bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                localPunchoutTrace.Flush();
            }
            Check(!result && bytes == 0, "quiet stub tick allocated bytes (reused args, no flush): " + bytes);
            Expect("frames=48");
            EndLocalPunchoutTrace("reset");
            Expect("reason=reset");
            Check(localPunchoutTrace == null, "floor reset");
            return "PASS #2366 C# 5: input/timing, skipped-frame replacement, >50ms, bounds, cleanup, protocol 255/412; "
                + "4800 quiet stub ticks (reused args, no details, summaries or logging): 0 current-thread managed bytes allocated";
        }
    }
}
'@
$source = $trace + [Environment]::NewLine + $harness.Replace('// INPUT_POSTFIX', $postfix)
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run2366()
