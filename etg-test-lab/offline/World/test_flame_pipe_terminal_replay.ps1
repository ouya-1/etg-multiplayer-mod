#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
. "$root/tools/test_input_index.ps1"
$sources = foreach ($unit in 'Environment','EnvironmentSceneObjects','EnvironmentReplayViews') {
    $path = "World/EtgMultiplayer$unit.cs"
    @{Path=$path;Text=[IO.File]::ReadAllText("$root/src/$path")}
}
$index = New-TestInputIndex -VirtualSource ($sources + @{Path='Scene.cs';Text='public class ForgeFlamePipeController {} namespace UnityEngine { public class Component {} }'})
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$burst = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name TryBurstFlamePipe).Source
$dispatch = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name TryReplayEnvironmentState).Node
$trap = $dispatch.Body.Statements | Where-Object { [string]$_.Condition -eq 'kind == EnvironmentTrap' }
$replay = $trap.Statement.Statements | Where-Object { $_.ToString() -match '\b(FindFlamePipe|TryBurstFlamePipe)\(' }
$fixture = @'
using System;
public class FlamePipeReplay {
    static class BraveTime { public static float ScaledTimeSinceStartup; }
    class State { public float? flamePipeEndsAt; }
    readonly System.Collections.Generic.Dictionary<int, State> environmentStates = new System.Collections.Generic.Dictionary<int, State>();
    FlamePipeReplay environmentState { get { return this; } }
    class Animator {
        public bool enabled;
        public Animator renderer { get { return this; } }
        public string last;
        public void PlayAndDisableRenderer(string name) { last = name; enabled = false; }
    }
    class ForgeFlamePipeController {
        public bool m_hasBurst;
        public float TimeToSpew = 7.5f, startedFor;
        public int starts;
        public string EndSpriteName = "spent", OutAnimationName = "out", shown;
        public ForgeFlamePipeController sprite { get { return this; } }
        public void SetSprite(string name) { shown = name; }
        public Animator[] vfxAnimators = { new Animator { enabled = true }, new Animator() };
        public object HandleBurst() { return this; }
        public void StartCoroutine(object routine) { starts++; startedFor = TimeToSpew; }
    }
    ForgeFlamePipeController target;
    ForgeFlamePipeController FindFlamePipe(int id, int position, float lookupRefreshAt) { return target; }
    __BURST__
    bool Replay() {
        int id = 17, position = 0;
        float lookupRefreshAt = 0;
        __REPLAY__
        return false;
    }
    public static void Run() {
        var client = new FlamePipeReplay();
        var pipe = client.target = new ForgeFlamePipeController();
        BraveTime.ScaledTimeSinceStartup = 101f;
        var state = client.environmentStates[17] = new State { flamePipeEndsAt = 101f };
        if (!client.Replay() || !pipe.m_hasBurst) throw new Exception("expired pipe not latched");
        if (pipe.starts != 0) throw new Exception("expired replay restarted HandleBurst for " + pipe.startedFor + " seconds");
        if (pipe.shown != "spent" || pipe.vfxAnimators[0].last != "out" || pipe.vfxAnimators[1].last != null)
            throw new Exception("expired replay lost terminal sprite or VFX cleanup");
        state.flamePipeEndsAt = 104f;
        client.target = null;
        if (client.Replay()) throw new Exception("missing target incorrectly confirmed");
        BraveTime.ScaledTimeSinceStartup = 102.5f;
        pipe = client.target = new ForgeFlamePipeController();
        if (!client.Replay() || !client.Replay() || pipe.starts != 1 || pipe.startedFor != 1.5f)
            throw new Exception("deferred replay did not start exactly once for remaining duration");
        BraveTime.ScaledTimeSinceStartup = 105f;
        pipe = client.target = new ForgeFlamePipeController();
        if (!client.Replay() || !pipe.m_hasBurst || pipe.starts != 0) throw new Exception("expired while waiting for target");
        pipe = new ForgeFlamePipeController();
        if (!TryBurstFlamePipe(pipe) || pipe.starts != 1 || pipe.startedFor != 7.5f) throw new Exception("host duration changed");
    }
}
'@
$code = $fixture.Replace('__BURST__',$burst).Replace('__REPLAY__',($replay -join "`n"))
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
[FlamePipeReplay]::Run()
Write-Host 'PASS flame pipe terminal replay'
