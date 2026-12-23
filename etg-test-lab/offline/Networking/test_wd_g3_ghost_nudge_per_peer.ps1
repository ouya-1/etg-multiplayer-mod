# WD-G3: exercise the production clip decision with no Unity or game assemblies.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$source = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerModPresentationUi.cs'))

function Extract([string]$name, [string]$pattern, [string]$code = $source) {
    $parts = [regex]::Matches($code, '(?ms)' + $pattern)
    if ($parts.Count -ne 1) { throw "Expected one $name, found $($parts.Count)" }
    $parts[0].Groups['body'].Value
}

$heartbeat = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerModNetworkHeartbeat.cs'))
$peer = Extract 'Peer class' '^([ \t]*)internal sealed class Peer\s*\{(?<body>.*?)^\1\}' $heartbeat
$fields = Extract 'peer frame fields' '(?<body>public byte presClip, presFrame, presOverrideAnimKind;\s*public float ghostFrameNudgeAt\s*=\s*[-.0-9]+f;)' $peer
$timing = Extract 'cooldown and counters' '(?<body>internal const float GhostFrameNudgeSeconds\s*=\s*[.0-9]+f;\s*internal long ghostFrameNudges, ghostFrameWouldRestart;)'
$reset = Extract 'successful MakeGhost reset' 'go = MakeGhost\(host, p\);\s*if \(go != null\)\s*\{\s*(?<body>p\.ghostFrameNudgeAt\s*=\s*[-.0-9]+f;)'
$decision = Extract 'clip decision' '(?<body>bool clipChanged = poseClip .*?)(?=tk2dBaseSprite bodySpr = ghostBody\.animatorSprite;)'

$playback = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerEnemyChildPlayback.cs'))
$readFrame = (Extract 'exact ReadFrame' '^(?<body>        public static int ReadFrame\(.*?^        \})' $playback).Replace('tk2dSpriteAnimator','Animator')
$seek = (Extract 'exact Seek' '^(?<body>        internal static void Seek\(.*?^        \})' $playback).Replace('tk2dSpriteAnimator','Animator')
$harness = @"
using System;

public sealed class WdG3GhostNudge
{
    $timing
    private sealed class Peer
    {
        $($fields.Replace(", presOverrideAnimKind;", ";"))
        public Animator anim = new Animator();
    }

    private static class Time { public static float unscaledTime; }
    private static class Mathf
    {
        public static int Abs(int x) { return Math.Abs(x); }
        public static float Min(float x, float y) { return Math.Min(x, y); }
        public static int Clamp(int x, int min, int max) { return Math.Max(min, Math.Min(x, max)); }
    }

    private sealed class tk2dSpriteAnimationClip
    {
        public float fps = 10f;
        public int[] frames = new int[20];
        public enum WrapMode { Loop, RandomFrame, PingPong }
        public WrapMode wrapMode = WrapMode.Loop;
    }
    private static readonly tk2dSpriteAnimationClip clip = new tk2dSpriteAnimationClip();
    private static class EnemyChildPlayback { $readFrame $seek }
    private sealed class Animator
    {
        public tk2dSpriteAnimationClip CurrentClip = clip;
        public int CurrentFrame, sets, plays;
        public float clipTime;
        public void Play(tk2dSpriteAnimationClip c, float start, float fps)
        {
            plays++;
            CurrentClip = c;
            CurrentFrame = (int)(start * c.fps);
        }
        public void SetFrame(int frame, bool triggerEvent)
        {
            Check(!triggerEvent, "A nudge triggered animation events");
            sets++;
            CurrentFrame = frame;
        }
    }

    private void Drive(Peer p)
    {
        Animator anim = p.anim;
        tk2dSpriteAnimationClip poseClip = clip;
        bool localFallback = false;
        $decision
    }

    private static void Rebuild(Peer p)
    {
        p.anim = new Animator();
        $reset
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private void Visit(Peer p, int drift, int expected)
    {
        // Restore drift on every visit so the mid-window check really tests throttling.
        p.anim.CurrentFrame = p.presFrame + drift;
        int before = p.anim.sets;
        Drive(p);
        string at = " at t=" + Time.unscaledTime + ", target=" + p.presFrame + ", drift=" + drift;
        Check(p.anim.sets - before == expected, "Unexpected nudge count" + at);
        Check(p.anim.CurrentFrame == p.presFrame + (expected == 0 ? drift : 0), "Wrong frame" + at);
        Check(p.anim.plays == 0, "Unchanged clip restarted" + at);
    }

    private void Traversal(bool reverse)
    {
        Peer a = new Peer { presClip = 0, presFrame = 6 };
        Peer b = new Peer { presClip = 0, presFrame = 9 };
        Check(a.ghostFrameNudgeAt == -99f && b.ghostFrameNudgeAt == -99f, "New peer not ready");
        float[] times = { 0f, 0.10f, 0.21f };
        int[] totals = { 2, 0, 2 };
        for (int i = 0; i < times.Length; i++)
        {
            Time.unscaledTime = times[i];
            long before = ghostFrameNudges;
            Visit(reverse ? b : a, 4, totals[i] / 2);
            Visit(reverse ? a : b, 4, totals[i] / 2);
            Check(ghostFrameNudges - before == totals[i], "Wrong aggregate nudge count");
            Check(ghostFrameWouldRestart == 2 * (i + 1), "Wrong aggregate drift count");
        }

        Time.unscaledTime = 0.22f;
        Rebuild(a);
        Check(a.ghostFrameNudgeAt == -99f, "Rebuilt ghost retained cooldown");
        Visit(a, -4, 1);
        Visit(b, 4, 0);
    }

    private void ThresholdAndPlay()
    {
        Time.unscaledTime = 0f;
        Peer p = new Peer { presClip = 0, presFrame = 8 };
        for (int drift = -3; drift <= 3; drift++) Visit(p, drift, 0);
        Check(ghostFrameWouldRestart == 2, "Diagnostic threshold changed");
        p.anim.CurrentClip = new tk2dSpriteAnimationClip();
        Drive(p);
        Drive(p);
        Check(p.anim.plays == 1 && p.anim.sets == 0, "Clip change must Play exactly once");
    }

    public static void Run()
    {
        Check(GhostFrameNudgeSeconds == 0.2f, "Unexpected cooldown duration");
        new WdG3GhostNudge().Traversal(false);
        new WdG3GhostNudge().Traversal(true);
        new WdG3GhostNudge().ThresholdAndPlay();
    }
}
"@

if ($PSVersionTable.PSEdition -eq 'Desktop') {
    $options = New-Object System.CodeDom.Compiler.CompilerParameters
    $options.GenerateInMemory = $true
    $options.CompilerOptions = '/langversion:5'
    Add-Type -TypeDefinition $harness -CompilerParameters $options
} else {
    Add-Type -TypeDefinition $harness -CompilerOptions '/langversion:5'
}
[WdG3GhostNudge]::Run()
'PASS WD-G3: A->B and B->A each 2/0/2; drift <= 3, Play, counters and rebuild isolation OK.'
