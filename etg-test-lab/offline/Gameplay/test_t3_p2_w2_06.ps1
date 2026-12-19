#requires -Version 7.0
# T3-P2-W2-06 / #2647: offline only. Roslyn sources and compiled projection stay in memory.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$fields = 'bossMusicTrack','bossMusicPlaying','bossMusicNextSendAt','bossMusicVictoryEnding','bossMusicStops','clientBossMusicPlaying'
$aliases = 'bossMusicTrack','bossMusicPlaying','clientBossMusicPlaying'

function Check-Access($root, $path, $owner) {
    foreach ($t in $root.DescendantTokens()) {
        if ($t.RawKind -ne [int][SyntaxKind]::IdentifierToken -or $t.ValueText -cnotin $fields) { continue }
        $inside = $owner -and $owner.Span.Contains($t.Span)
        $n = $t.Parent
        if ($n -is [VariableDeclaratorSyntax]) {
            if (!$inside -or $n.Parent.Parent.Modifiers.ToString() -cne 'private') { throw "Invalid field: $n in $path" }
            continue
        }
        if ($n -is [PropertyDeclarationSyntax]) {
            if ($path -cne 'EtgMultiplayerBossMusic.cs' -or $t.ValueText -cnotin $aliases -or
                $n.AccessorList.Accessors.Count -ne 1 -or $n.AccessorList.Accessors[0].Keyword.Text -cne 'get') {
                throw "Invalid facade: $n in $path"
            }
            continue
        }
        while ($n.Parent -is [ParenthesizedExpressionSyntax] -or $n.Parent -is [MemberAccessExpressionSyntax]) { $n = $n.Parent }
        $p = $n.Parent
        if (($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -in 'ref','out') -or
            ($p -is [PrefixUnaryExpressionSyntax] -and $p.OperatorToken.ValueText -eq '&')) {
            throw "Escape: $p in $path"
        }
        if ($inside) { continue }
        if (($p -is [AssignmentExpressionSyntax] -and $p.Left -eq $n) -or
            (($p -is [PostfixUnaryExpressionSyntax] -or $p -is [PrefixUnaryExpressionSyntax]) -and $p.OperatorToken.ValueText -in '++','--')) {
            throw "External write: $p in $path"
        }
        if ($t.ValueText -cnotin $aliases) { throw "Private storage access: $n in $path" }
    }
}

$roots = @{}
$project = 'BossMusic','BossMusicPlaybackCore','BossLocalPlaybackCore','BossMusicWire','Identity','SessionAuthorityAccess','Protocol','PastScene','SequentialPasts'
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Force -Filter '*.cs')
foreach ($file in $files) {
    $code = [IO.File]::ReadAllText($file.FullName)
    $tree = [CSharpSyntaxTree]::ParseText($code, $parse)
    $owner = $null
    $key = $file.BaseName -creplace '^EtgMultiplayer',''
    if ($key -cin $project) {
        if ($roots.ContainsKey($key)) { throw "Ambiguous $key" }
        $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        if ($errors.Count) { throw "$key syntax: $errors" }
        $roots[$key] = $tree.GetRoot()
        if ($key -ceq 'BossMusicPlaybackCore') {
            $core = $owner = $roots[$key].Members[0].Members[0]
            if ($core.Identifier.ValueText -cne $key -or $core.Modifiers.ToString() -cne 'internal sealed') { throw 'Core declaration' }
        }
    }
    # All files parsed; walk tokens only where a target or escaped identifier could occur.
    if ($code -cmatch 'bossMusic|clientBossMusic|\\[uU]|\p{Cf}') { Check-Access $tree.GetRoot() $file.Name $owner }
}
if ($roots.Count -ne $project.Count) { throw "Missing sources: $($roots.Keys)" }

$bad = 'x.bossMusicPlaying = true;', 'this.bossMusicTrack += "x";', '++bossMusicStops;', 'x.bossMusicStops--;',
       'Use(ref x.bossMusicNextSendAt);', 'Use(out clientBossMusicPlaying);', 'bossMusicVictoryEnding ^= true;', 'bossMusic\u0054rack = "";'
$negatives = 0
foreach ($s in $bad) {
    $fake = [CSharpSyntaxTree]::ParseText("class Outside { void M() { $s } }", $parse)
    try { Check-Access $fake.GetRoot() 'synthetic' $null }
    catch {
        if ($_.Exception.Message -notmatch '^(External write|Escape):') { throw }
        $negatives++
        continue
    }
    throw "Missed synthetic write: $s"
}

function Select-Class($key, $name = 'EtgMultiplayerPlugin') {
    $found = @($roots[$key].Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one $name in $key" }
    $found[0]
}
function Take-Members($type, [string[]]$names) {
    foreach ($name in $names) {
        $found = @(foreach ($m in $type.Members) {
            if ($m -is [FieldDeclarationSyntax]) { if ($m.Declaration.Variables[0].Identifier.ValueText -ceq $name) { $m } }
            elseif ($m.Identifier.ValueText -ceq $name) { $m }
        })
        if ($found.Count -ne 1) { throw "Expected one $name in $($type.Identifier)" }
        $found[0]
    }
}
$music = Select-Class BossMusic
$past = Select-Class PastScene
$seq = Select-Class SequentialPasts
$wire = Select-Class BossMusicWire BossMusicWire
$local = Select-Class BossLocalPlaybackCore EtgMultiplayerBossLocalPlaybackCore
$constants = Take-Members (Select-Class Protocol WireProtocol) @('Magic','Revision')
$identityAlias = Take-Members (Select-Class SessionAuthorityAccess) 'ProtocolRevision'
$identityRevision = Take-Members (Select-Class Identity ParticipantIdentityFlow) 'ProtocolRevision'
if (($identityAlias.DescendantTokens().Text -join '') -cne 'privateconstbyteProtocolRevision=EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision;' -or
    ($identityRevision.DescendantTokens().Text -join '') -cne 'internalconstbyteProtocolRevision=WireProtocol.Revision;') {
    throw 'Actual participant protocol revision forwarding changed'
}
$binding = Take-Members $music 'bossMusicPlayback'
if ($binding.ToString() -cne 'private readonly BossMusicPlaybackCore bossMusicPlayback = new BossMusicPlaybackCore();') { throw 'Owner binding' }
$storage = foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax]) { foreach ($v in $m.Declaration.Variables) { $v.Identifier.ValueText } }
}
if (($storage -join ',') -cne ($fields -join ',')) { throw 'Unexpected storage' }

# Expand real clear commands in place: include the original right-to-left stops/starts reset.
$clear = Take-Members $music 'ClearBossMusicState'
$expanded = foreach ($s in $clear.Body.Statements) {
    if ($s.ToString() -cmatch '^bossMusicPlayback\.(\w+)\(\);$') {
        (Take-Members $core $Matches[1]).Body.Statements
    } else { $s }
}
$expected = @'
bossMusicState.clientBossMusicYieldedToPunchout = false;
bossMusicTrack = ""; bossMusicPlaying = false;
bossMusicOwnerId = 0; bossMusicRoomX = bossMusicRoomY = 0; bossMusicSequence = 0;
bossMusicNextSendAt = 0f; bossMusicStops = 0; bossMusicStarts = 0; bossMusicVictoryEnding = false;
bossMusicDragunTwo = false; bossMusicState.clientBossMusicVictoryEnding = false;
clientBossMusicDragunTwo = false; bossMusicAppliedDragunTwo = false;
bossMusicState.bossMusicAppliedSequence = 0; clientBossMusicTrack = ""; clientBossMusicPlaying = false;
bossMusicState.clientBossMusicOwnerId = 0;
'@
if (!(($expanded -join '' -replace '\s','').Contains(($expected -replace '\s','')))) { throw 'Clear order changed' }

$members = @(
    foreach ($m in $music.Members) {
        if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch 'static|const') { $m }
    }
    Take-Members $music $aliases
    Take-Members $music @('BossMusicState','BossMusicVictoryStateField','DragunTwoTrack','PublishHostBossMusic',
        'BossMusicSwitchedPostfix','BossMusicDragunTwoPostfix','BossMusicEndPrefix','BossMusicEndedPostfix',
        'TickBossMusic','HandleBossMusic','ClearBossMusicState')
    $identityAlias
    Take-Members $past @('clientEndingAnthemPlayed','hostEndingWatchdogActive','PastSceneCreditsPrefix',
        'OnSequentialPastCreditsIntercept','ApplyPastSceneCredits','PastSceneNoLocalDirector')
    Take-Members $seq 'OnSequentialPastCreditsIntercept'
)

# Real publication, wire, receive, native stop, reset and both Past paths. Only engine/scene services are stand-ins.
$projection = @"
using System;
using System.Text;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
namespace EtgMultiplayer {
    public static class WireProtocol { $($constants -join ' ') }
    internal static class ParticipantIdentityFlow { $identityRevision }
    $wire
    $local
    $core
    public partial class EtgMultiplayerPlugin {
        $($members -join [Environment]::NewLine)

        static EtgMultiplayerPlugin Instance;
        static class Time { public static float unscaledTime; }
        static class AccessTools { public static FieldInfo Field(Type t, string n) { return t.GetField(n); } }
        public class GameObject { public T GetComponent<T>() where T:class { return null; } }
        struct IntVector2 { public int x,y; }
        class AIActor { public AIActor ParentRoom,area; public IntVector2 basePosition; }
        class EnemyState { public AIActor actor; }
        Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
        public class DungeonFloorMusicController {
            public bool m_isVictoryState, guarded;
            public void EndBossMusicNoVictory() {
                guarded = Instance.bossLocalPlayback.Applying && Instance.bossMusicPlaying;
                throw new Exception("simulated controller failure");
            }
        }
        class GameManager {
            public static GameManager Instance = new GameManager();
            public static bool HasInstance = true;
            public enum LevelOverrideState { None, END_TIMES }
            public LevelOverrideState CurrentLevelOverrideState;
            public DungeonFloorMusicController DungeonMusicController = new DungeonFloorMusicController();
            public GameObject gameObject = new GameObject();
            public int flushes;
            public void FlushMusicAudio() { flushes++; }
        }
        bool IsClient, verboseLogs, sessionStarted = true, hosting = true, punch;
        int hostFloorCounter, myFloor;
        uint sessionEpoch;
        int sends;
        byte[] last;
        bool BroadcastWorldPacket(byte[] p) { sends++; last = p; return true; }
        void LogBoth(string s) {}
        void TickClientBossMusic() {}
        void StopBossMusicEmitter(GameObject emitter) {}
        bool IsParallelPunchoutActive() { return punch; }

        bool pastSceneActive, queued, advance, stoppedAtAdvance;
        object pastSceneArk;
        bool IsSequentialPastTransitionLocked() { return false; }
        bool HasEligibleQueuedSequentialPast() { return queued; }
        bool TryAdvanceToNextQueuedPast() { stoppedAtAdvance = !bossMusicPlaying; return advance; }
        IEnumerator WaitSequentialPastTransitionCR(uint epoch, int floor) { yield break; }
        IEnumerator HostEndingSettlementWatchdogCR(int floor, uint epoch) { yield break; }
        void StartCoroutine(IEnumerator routine) {}
        static class PastSceneWire { public class Frame { public bool Visible; public float[] Values = new float[8]; } }
        class GameUIRoot {
            public static GameUIRoot Instance = new GameUIRoot();
            public GameUIRoot Manager { get { return this; } }
            public Transform transform = new Transform();
        }
        class Transform {
            public Transform Find(string key) { return key == "CreditsPanel" ? this : null; }
            public T GetComponent<T>() where T:new() { return new T(); }
        }
        class dfControl { public bool IsVisible; public void BringToFront() {} }
        class dfScrollPanel : dfControl {
            public bool IsInteractive;
            public Vector3 RelativePosition;
            public RectOffset ScrollPadding;
            public Vector2 ScrollPosition;
            public void SendToBack() {}
        }
        struct Vector2 { public Vector2(float x, float y) {} }
        struct Vector3 { public Vector3(float x, float y, float z) {} }
        struct RectOffset { public RectOffset(int l, int r, int t, int b) {} }
        static class TimeTubeCreditsController { public static bool IsTimeTubing; }
        static class AkSoundEngine { public static void PostEvent(string s, GameObject go) {} }
"@
$projection += [Environment]::NewLine + @'
        static int checks;
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        float Due { get { return (float)typeof(BossMusicPlaybackCore).GetField("bossMusicNextSendAt",hidden).GetValue(bossMusicPlayback); } }
        bool Defaults() {
            return bossMusicTrack == "" && !bossMusicPlaying && Due == 0f && !bossMusicPlayback.VictoryEnding
                && bossMusicPlayback.Stops == 0 && !clientBossMusicPlaying;
        }
        void Tick(float now) { Time.unscaledTime = now; TickBossMusic(); }
        public static int Run() {
            Type t = typeof(BossMusicPlaybackCore);
            const BindingFlags all = hidden | BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
            Check(t.GetFields(all).Length == 6, "six fields");
            foreach (FieldInfo f in t.GetFields(all)) Check(f.IsPrivate && !f.IsStatic, f.Name);
            foreach (PropertyInfo p in t.GetProperties(all)) Check(!p.CanWrite, p.Name);
            foreach (MethodInfo m in t.GetMethods(all)) {
                Type r = m.ReturnType;
                Check(r == typeof(void) || r == typeof(bool) || r == typeof(int) || r == typeof(string), "return: " + m.Name);
                foreach (ParameterInfo arg in m.GetParameters()) Check(!arg.ParameterType.IsByRef, "ref: " + m.Name);
            }
            var a = Instance = new EtgMultiplayerPlugin();
            var b = new EtgMultiplayerPlugin();
            var x = a.bossMusicPlayback;
            var y = b.bossMusicPlayback;
            Check(x != y && a.Defaults() && b.Defaults(), "defaults");
            a.Tick(1f);
            Check(a.sends == 0, "quiet before first track");
            a.PublishHostBossMusic("Intro",null);
            Check(x.Playing && a.bossMusicTrack == "Intro" && a.Due == 0f && b.Defaults(), "isolated start");
            a.Tick(1f);
            Check(a.sends == 1 && a.Due == 1.5f && a.last.Length == 90 && a.last[4] == 0xCF && a.last[5] == 1
                && a.last[6] == 0 && a.last[7] == WireProtocol.Revision && BossMusicWire.ReadName(a.last) == "Intro", "play frame");
            a.Tick(1.499f); Check(a.sends == 1, "play early");
            a.Tick(1.5f); Check(a.sends == 2 && a.Due == 2f, "play deadline");
            b.PublishHostBossMusic("Independent",null);
            b.Tick(9f);
            b.IsClient = true;
            b.HandleBossMusic(a.last);
            Check(y.ClientPlaying && b.clientBossMusicTrack == "Intro" && !x.ClientPlaying, "client frame");
            var frame = new PastSceneWire.Frame();
            frame.Values[7] = 1;
            b.ApplyPastSceneCredits(frame);
            b.ApplyPastSceneCredits(frame);
            Check(!b.clientBossMusicPlaying && b.clientBossMusicTrack == "Intro" && b.clientEndingAnthemPlayed
                && GameManager.Instance.flushes == 1, "client credits once");
            Check(y.Playing && y.Track == "Independent" && y.Stops == 0 && !y.VictoryEnding && b.Due == 9.5f, "client stop independent");
            b.HandleBossMusic(a.last);
            Check(!y.ClientPlaying, "same sequence not re-applied");
            frame.Values[7] = 0;
            b.ApplyPastSceneCredits(frame);
            Check(!b.clientEndingAnthemPlayed, "anthem latch released");

            IEnumerator wait = null;
            Check(PastSceneCreditsPrefix(ref wait) && a.hostEndingWatchdogActive, "normal credits");
            Check(!x.Playing && x.Track == "" && x.VictoryEnding && x.Stops == 1 && a.Due == 0f, "host stop");
            a.Tick(1.5f);
            Check(a.sends == 3 && a.Due == 3.5f && a.last[5] == 0 && a.last[6] == BossMusicWire.FlagVictory
                && BossMusicWire.ReadName(a.last) == "", "immediate victory stop");
            b.HandleBossMusic(a.last);
            Check(!y.ClientPlaying && b.clientBossMusicTrack == "" && b.bossMusicState.clientBossMusicVictoryEnding, "mirror stopped");
            PastSceneCreditsPrefix(ref wait);
            Check(x.Stops == 1 && a.Due == 3.5f, "repeat credits no-op");
            a.Tick(3.499f); Check(a.sends == 3, "stop early");
            a.Tick(3.5f); Check(a.sends == 4 && a.Due == 5.5f, "stop deadline");
            BossMusicDragunTwoPostfix(null);
            Check(a.Due == 0f && x.Track == DragunTwoTrack && x.Playing && x.VictoryEnding, "direct switch");
            a.Tick(3.5f);
            Check(a.sends == 5 && a.last[6] == BossMusicWire.FlagDragunTwo && a.Due == 4f, "victory masked on play");
            a.queued = a.advance = true;
            Check(!PastSceneCreditsPrefix(ref wait) && wait != null && a.stoppedAtAdvance, "sequential intercept");
            Check(!x.Playing && x.Track == "" && x.Stops == 2 && x.VictoryEnding && a.Due == 0f, "sequential stop");
            a.PublishHostBossMusic("Next",null);
            a.advance = false;
            Check(PastSceneCreditsPrefix(ref wait) && x.Stops == 3, "fallthrough counts once");
            a.queued = false;
            a.PublishHostBossMusic("Silent",null);
            Check(!BossMusicEndPrefix(null) && !x.Playing && !x.VictoryEnding && x.Stops == 4, "silent end");
            BossMusicEndedPostfix(null);
            Check(x.Stops == 4, "postfix after silent stop");
            a.Tick(4f);
            Check(a.last[5] == 0 && a.last[6] == 0 && a.Due == 6f, "ordinary stopped frame");
            var controller = GameManager.Instance.DungeonMusicController;
            BossMusicSwitchedPostfix("Local",null);
            Check(a.bossLocalPlayback.Active && BossMusicEndPrefix(controller) && a.Due == 0f, "native start");
            BossMusicEndedPostfix(controller);
            Check(!a.bossLocalPlayback.Active && !x.VictoryEnding && x.Stops == 5, "native no victory");
            controller.m_isVictoryState = true;
            BossMusicSwitchedPostfix("Final",null);
            BossMusicEndedPostfix(controller);
            Check(!x.Playing && x.Track == "" && x.VictoryEnding && x.Stops == 6 && a.Due == 0f, "native victory");

            // Make all six values non-default, including the latched victory bit from the last stop.
            BossMusicSwitchedPostfix("Reset",null);
            a.Tick(7f);
            a.IsClient = true;
            a.HandleBossMusic(a.last);
            a.IsClient = false;
            Check(x.Playing && x.Track == "Reset" && a.Due == 7.5f && x.Stops == 6 && x.VictoryEnding && x.ClientPlaying, "reset setup");
            a.ClearBossMusicState();
            Check(controller.guarded && !a.bossLocalPlayback.Applying && !a.bossLocalPlayback.Active, "finally after controller failure");
            Check(a.Defaults() && a.bossMusicStarts == 0 && a.bossMusicSequence == 0 && a.clientBossMusicTrack == "", "reset");
            a.ClearBossMusicState();
            int before = a.sends;
            a.Tick(12f);
            Check(a.Defaults() && a.sends == before && y.Playing && y.Track == "Independent" && b.Due == 9.5f, "isolated repeated reset");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5','/warn:0'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W2-06 #2647 src=$($files.Count) private=6 externalWrites=0 refOut=0 mutableReturns=0 negatives=$negatives/$($bad.Count) C#5 checks=$checks clearOrder=PASS play/stop=0.5/2s 0xCF=90B"
