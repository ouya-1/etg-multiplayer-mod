param(
    [string]$TestsRoot = '',
    [string]$ProjectRoot = '',
    [switch]$CompileFixture,
    [switch]$SkipBehavior
)
# #241 offline guard for the bounded presented-frame waits and the shared frame-stall gate.
# Static + synthetic + (optional) Unity-stub behavior + fixture compile. No game process,
# no Unity runtime; a green run here never claims native behavior.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = if ($ProjectRoot) { $ProjectRoot } else { Split-Path $PSScriptRoot -Parent }
$tests = if ($TestsRoot) { $TestsRoot } else { $PSScriptRoot }
$game = Split-Path $project -Parent
$run = Join-Path $project ('build/lane-241-a1/guard/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run -Force
$script:checks = 0
$script:failures = 0
$lines = New-Object System.Collections.Generic.List[string]
function Check([bool]$Value, [string]$Name) {
    $script:checks++
    $lines.Add($(if ($Value) { 'PASS ' } else { 'FAIL ' }) + $Name)
    if (-not $Value) { $script:failures++ }
}
function Read-Text([string]$Path) { return [IO.File]::ReadAllText($Path) }

# ---------------- static: raw WaitForEndOfFrame allowlist ----------------
$wfe = '^\s*yield\s+return\s+new\s+WaitForEndOfFrame\s*\(\s*\)\s*;'
$expected = @{
    'FourPlayerEnemyTeleportScenario.cs' = 2
    'FourPlayerEnvironmentScenario.cs' = 1
    'FourPlayerHudScenario.cs' = 2
    'FourPlayerLobbyReturnScenario.cs' = 1
    'FourPlayerMenuScenario.cs' = 1
    'FourPlayerMeshesScenario.cs' = 2
    'FourPlayerNativeCleanupScenario.cs' = 2
    'FourPlayerNativeRangeScenario.cs' = 1
    'FourPlayerScenario.cs' = 1
    'FourPlayerShotsScenario.cs' = 1
    'FourPlayerShotsWeapons.cs' = 2
    'TestDungeonGunVisibilityCases.cs' = 1
    'ReportedIssuesProbe.cs' = 1
    'FourPlayerFrameWaitBound.cs' = 1
}
$total = 0
foreach ($file in Get-ChildItem -LiteralPath $tests -Filter '*.cs' -File) {
    $hits = @([regex]::Matches((Read-Text $file.FullName), $wfe, 'Multiline')).Count
    if ($hits -eq 0) { continue }
    if (-not $expected.ContainsKey($file.Name)) {
        Check $false ("raw WaitForEndOfFrame outside allowlist: " + $file.Name + " x" + $hits)
        $total += $hits
        continue
    }
    Check ($hits -eq $expected[$file.Name]) ("raw WaitForEndOfFrame count " + $file.Name)
    $total += $hits
}
Check ($total -eq 19) 'raw WaitForEndOfFrame total is 17 pump + ReportedIssues + helper'
$fps = Read-Text (Join-Path $tests 'FourPlayerScenario.cs')
$intercept = $fps.IndexOf('next is WaitForEndOfFrame')
$push = $fps.IndexOf('IEnumerator nested = next as IEnumerator;')
Check ($intercept -ge 0 -and $push -gt $intercept) 'pump intercept precedes nested push'
$rip = Read-Text (Join-Path $tests 'ReportedIssuesProbe.cs')
Check ($rip.IndexOf('next is WaitForEndOfFrame') -ge 0 -and
    $rip.IndexOf('next is WaitForEndOfFrame') -lt $rip.IndexOf('yield return next;')) 'reported-issues intercept precedes yield'
foreach ($capture in @('FourPlayerLobbyPresentationScenario.cs','FourPlayerLobbyReliabilityScenario.cs')) {
    $captureText = Read-Text (Join-Path $tests $capture)
    Check ($captureText -match 'FourPlayerFrameWaitBound\.PresentedFrame\(' -and
        $captureText -match 'CaptureScreenshotAsTexture\(1\)' -and $captureText -match 'frame == null') ('capture inside presented-frame waiter ' + $capture)
}
foreach ($stub in @('CannonbalrogSmokeTests.cs','DemonWallDeathCaptureTests.cs','MineFlayerTrailTests.cs')) {
    $path = Join-Path $tests $stub
    if (-not (Test-Path -LiteralPath $path)) { continue }
    $text = Read-Text $path
    Check ($text -match 'class\s+WaitForEndOfFrame' -and $text -notmatch $wfe) ('stub whitelist ' + $stub)
}

# ---------------- static: helper, runners, gate shape ----------------
$helper = Join-Path $tests 'FourPlayerFrameWaitBound.cs'
Check (Test-Path -LiteralPath $helper) 'helper file exists'
if (Test-Path -LiteralPath $helper) {
    $h = Read-Text $helper
    Check ($h -match 'public static IEnumerator PresentedFrame\(MonoBehaviour host') 'helper A1 host signature'
    Check ($h -match 'host\.StartCoroutine\(' -and $h -match 'WaitForEndOfFrame') 'helper starts real WFE waiter'
    Check ($h -match 'FRAME-WAIT-TIMEOUT') 'helper emits FRAME-WAIT-TIMEOUT'
}
$rules = Join-Path $tests 'ProbeRunRules.ps1'
$rulesText = Read-Text $rules
Check ([regex]::Matches($rulesText, 'function Get-ProbeFrameStallFailure').Count -eq 1) 'single shared stall function'
Check ($rulesText -match 'StorageIsolationWaived') 'storage waiver parameter present'
Check ($rulesText -match 'NATIVE_STORAGE_ISOLATION_UNVERIFIED:') 'fail-closed storage text preserved'
$four = Read-Text (Join-Path $tests 'run_four_player.ps1')
Check ($four -match 'safety-heartbeat\.log' -and $four -match 'Get-ProbeFrameStallFailure' -and $four -match 'window-evidence\.tsv') 'four-player gate/evidence wired'
Check ($four -notmatch 'pump-heartbeat') 'no new pump heartbeat file'
$r1 = Read-Text (Join-Path $tests 'run_r1_dungeon.ps1')
Check ($r1 -match 'Get-ProbeFrameStallFailure' -and $r1 -match 'window-evidence\.tsv') 'r1 gate/evidence wired'
$gen = Read-Text (Join-Path $tests 'run_generation_probe.ps1')
Check ($gen -match 'FourPlayerFrameWaitBound\.cs') 'generation csc list includes helper'
$layout = Read-Text (Join-Path $tests 'ProbeWindowLayout.ps1')
Check ($layout -match 'GetForegroundWindow' -and $layout -match 'IsIconic' -and $layout -match 'IsWindowVisible') 'read-only window API present'
Check ($layout -notmatch 'SetForegroundWindow|SetWindowPos|MoveWindow|ShowWindow') 'no window activation/move API'
$fixtureList = Read-Text (Join-Path $tests 'r1-fixture-sources.txt')
Check ([regex]::Matches($fixtureList, '(?m)^FourPlayerFrameWaitBound\.cs\s*$').Count -eq 1) 'r1 source list includes helper once'

# ---------------- synthetic: shared frame-stall gate ----------------
. $rules
$hasGate = $null -ne (Get-Command Get-ProbeFrameStallFailure -ErrorAction SilentlyContinue)
Check $hasGate 'shared stall function exists'
if ($hasGate) {
    $tmp = Join-Path $run 'synthetic'
    $null = New-Item -ItemType Directory -Path $tmp -Force
    $heartbeat = Join-Path $tmp 'safety-heartbeat.log'
    $now = [datetime]::UtcNow
    [IO.File]::WriteAllText($heartbeat, ($now.ToString('O') + [char]9 + '123' + [char]9 + '0' + [char]9 + '0' + "§n"))
    Check ((Get-ProbeFrameStallFailure -Runtime $tmp -Role 'A' -StaleSeconds 90 -StartedAt $now.AddMinutes(-5) -Now $now) -eq '') 'fresh heartbeat is healthy'
    (Get-Item -LiteralPath $heartbeat).LastWriteTimeUtc = $now.AddSeconds(-120)
    $stale = Get-ProbeFrameStallFailure -Runtime $tmp -Role 'A' -StaleSeconds 90 -StartedAt $now.AddMinutes(-5) -Now $now
    Check ($stale -like 'SAFETY_HEARTBEAT_TIMEOUT role=A*' -and $stale -match 'heartbeatStale=' -and $stale -match 'frame=123') 'stale heartbeat names timeout'
    [IO.File]::WriteAllText($heartbeat, ($now.ToString('O') + [char]9 + '456' + [char]9 + '0' + [char]9 + '0' + "§n"))
    Check ((Get-ProbeFrameStallFailure -Runtime $tmp -Role 'A' -StaleSeconds 90 -StartedAt $now.AddMinutes(-5) -Now $now) -eq '') 'recovered heartbeat is healthy'
    $empty = Join-Path $run 'no-heartbeat'
    $null = New-Item -ItemType Directory -Path $empty -Force
    Check ((Get-ProbeFrameStallFailure -Runtime $empty -Role 'B' -StartedAt $now.AddSeconds(-10) -StartupGraceSeconds 30 -Now $now) -eq '') 'missing heartbeat within grace is silent'
    $missing = Get-ProbeFrameStallFailure -Runtime $empty -Role 'B' -StartedAt $now.AddSeconds(-61) -StartupGraceSeconds 30 -Now $now
    Check ($missing -like 'SAFETY_NO_HEARTBEAT role=B*') 'missing heartbeat after grace named'
    $custom = Get-ProbeFrameStallFailure -Runtime $empty -Role 'B' -MissingCode 'CUSTOM_MISSING' -StartedAt $now.AddSeconds(-61) -StartupGraceSeconds 30 -Now $now
    Check ($custom -like 'CUSTOM_MISSING role=B*') 'missing code override honoured'
} else {
    Check $false 'synthetic stall cases skipped (function missing)'
}

# ---------------- waiver behavior ----------------
$waiverParam = $null -ne (Get-Command Assert-ProbeNativeStorageLaunch).Parameters['StorageIsolationWaived']
Check $waiverParam 'storage waiver parameter exists'
if ($waiverParam) {
    $waiverOut = @(Assert-ProbeNativeStorageLaunch -LaunchRequested $true -StorageIsolationWaived 2>&1)
    Check (($waiverOut -join ' ') -match 'NATIVE_STORAGE_ISOLATION_WAIVED') 'waived launch prints named INFO'
} else {
    Check $false 'waiver behavior skipped (parameter missing)'
}
$blocked = $false
try { Assert-ProbeNativeStorageLaunch -LaunchRequested $true } catch { $blocked = $_.Exception.Message.StartsWith('NATIVE_STORAGE_ISOLATION_UNVERIFIED:') }
Check $blocked 'unwaived launch still fails closed'
$quiet = @(Assert-ProbeNativeStorageLaunch -LaunchRequested $false 2>&1)
Check ($quiet.Count -eq 0) 'compile-only path stays silent'

# ---------------- behavior: A1 two-coroutine stub ----------------
if (-not $SkipBehavior) {
    $stubDir = Join-Path $run 'behavior'
    $null = New-Item -ItemType Directory -Path $stubDir -Force
    $stubs = @'
using System.Collections;
using System.Collections.Generic;
namespace UnityEngine
{
    public class WaitForEndOfFrame { }
    public static class Time
    {
        public static int frameCount;
        public static float realtimeSinceStartup;
    }
    public static class Application
    {
        public static bool isFocused;
        public static bool runInBackground = true;
    }
    public static class Screen
    {
        public static int width = 960;
        public static int height = 540;
    }
    public class MonoBehaviour
    {
        public void StartCoroutine(IEnumerator routine) { UnityRuntime.Add(routine); }
    }
    public static class UnityRuntime
    {
        public sealed class Co
        {
            public IEnumerator Routine;
            public bool WaitingForPresentation;
            public bool Dead;
            public Co(IEnumerator routine) { Routine = routine; }
        }
        public static readonly List<Co> Coroutines = new List<Co>();
        public static bool Presented;
        public static void Add(IEnumerator routine) { Coroutines.Add(new Co(routine)); }
        public static void Advance()
        {
            Time.frameCount++;
            Co[] snapshot = Coroutines.ToArray();
            foreach (Co co in snapshot)
            {
                if (co.Dead) continue;
                if (co.WaitingForPresentation)
                {
                    if (!Presented) continue;
                    co.WaitingForPresentation = false;
                }
                bool more;
                try { more = co.Routine.MoveNext(); }
                catch { co.Dead = true; continue; }
                if (!more) { co.Dead = true; continue; }
                if (co.Routine.Current is WaitForEndOfFrame) co.WaitingForPresentation = true;
            }
            Coroutines.RemoveAll(delegate(Co c) { return c.Dead; });
        }
        public static void Reset() { Coroutines.Clear(); Presented = false; Time.frameCount = 0; Time.realtimeSinceStartup = 0f; }
    }
}
'@
    $driver = @'
using System;
using System.Collections;
using UnityEngine;
public static class Driver
{
    private static int checkFailures;
    private static int waitFailures;
    private static int waitLogs;
    private static string lastMessage = "";
    private static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) checkFailures++;
    }
    private static bool Alive(IEnumerator routine)
    {
        foreach (UnityRuntime.Co co in UnityRuntime.Coroutines)
            if (ReferenceEquals(co.Routine, routine)) return true;
        return false;
    }
    private static void Healthy()
    {
        UnityRuntime.Reset();
        waitFailures = 0; waitLogs = 0; lastMessage = "";
        MonoBehaviour host = new MonoBehaviour();
        IEnumerator routine = FourPlayerFrameWaitBound.PresentedFrame(host, "healthy", 2f,
            delegate(string m) { waitLogs++; },
            delegate(string m) { waitFailures++; });
        UnityRuntime.Add(routine);
        int frames = 0;
        while (frames < 20)
        {
            if (frames == 2) UnityRuntime.Presented = true;
            UnityRuntime.Advance();
            frames++;
            if (!Alive(routine)) break;
        }
        Check(frames < 20, "healthy wait terminates after presentation");
        Check(waitFailures == 0 && waitLogs == 0, "healthy wait does not fail or log");
    }
    private static void Frozen()
    {
        UnityRuntime.Reset();
        waitFailures = 0; waitLogs = 0; lastMessage = "";
        MonoBehaviour host = new MonoBehaviour();
        IEnumerator routine = FourPlayerFrameWaitBound.PresentedFrame(host, "frozen", 2f,
            delegate(string m) { waitLogs++; lastMessage = m; },
            delegate(string m) { waitFailures++; lastMessage = m; });
        UnityRuntime.Add(routine);
        int frames = 0;
        while (frames < 40)
        {
            if (frames > 0) UnityEngine.Time.realtimeSinceStartup += 0.5f;
            UnityRuntime.Advance();
            frames++;
            if (!Alive(routine)) break;
        }
        Check(frames < 40, "frozen wait terminates by realtime bound");
        Check(waitFailures == 1, "frozen wait fails exactly once");
        Check(waitLogs == 1 && lastMessage.Contains("FRAME-WAIT-TIMEOUT") && lastMessage.Contains("label=frozen")
            && lastMessage.Contains("waitedMs=") && lastMessage.Contains("frame=") && lastMessage.Contains("focused=false")
            && lastMessage.Contains("runInBackground=true") && lastMessage.Contains("screen=960x540"), "frozen wait diagnostics fields");
    }
    private static void Recovered()
    {
        UnityRuntime.Reset();
        waitFailures = 0; waitLogs = 0; lastMessage = "";
        MonoBehaviour host = new MonoBehaviour();
        IEnumerator routine = FourPlayerFrameWaitBound.PresentedFrame(host, "recovered", 2f, null,
            delegate(string m) { waitFailures++; });
        UnityRuntime.Add(routine);
        int frames = 0;
        while (frames < 20)
        {
            if (frames == 1) UnityRuntime.Presented = true;
            UnityRuntime.Advance();
            frames++;
            if (!Alive(routine)) break;
        }
        Check(frames < 20 && waitFailures == 0, "recovered presentation passes after previous freeze");
    }
    public static void Main()
    {
        Healthy();
        Frozen();
        Recovered();
        Console.WriteLine(checkFailures == 0 ? "RESULT PASS" : "RESULT FAIL checks=" + checkFailures);
        Environment.Exit(checkFailures == 0 ? 0 : 1);
    }
}
'@
    [IO.File]::WriteAllText((Join-Path $stubDir 'UnityStubs.cs'), $stubs)
    [IO.File]::WriteAllText((Join-Path $stubDir 'Driver.cs'), $driver)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $stubDir 'Behavior.exe'
    if (-not (Test-Path -LiteralPath $helper)) {
        Check $false 'behavior cases skipped: helper missing'
    } else {
        $sources = @($helper, (Join-Path $stubDir 'UnityStubs.cs'), (Join-Path $stubDir 'Driver.cs'))
        try {
            $out = & $csc -nologo -codepage:65001 -noconfig -nostdlib+ -target:exe -langversion:5 "-out:$exe" $sources -r:mscorlib.dll -r:System.dll -r:System.Core.dll 2>&1
            $compileExit = $LASTEXITCODE
        } catch {
            $compileExit = 1
            $out = @($_.Exception.Message)
        }
        Check ($compileExit -eq 0) 'behavior stub compiles'
        if ($compileExit -eq 0) {
            try {
                $behavior = & $exe 2>&1
                $behaviorExit = $LASTEXITCODE
            } catch {
                $behaviorExit = 1
                $behavior = @($_.Exception.Message)
            }
            $behaviorText = ($behavior -join "`n")
            $behaviorText | Set-Content -LiteralPath (Join-Path $stubDir 'behavior.log') -Encoding UTF8
            Check ($behaviorExit -eq 0 -and $behaviorText -match 'RESULT PASS') 'behavior A1 healthy/frozen/recovered'
        }
    }
}

# ---------------- optional: fixture compile (anchored on run_r1_dungeon) ----------------
if ($CompileFixture -and -not (Test-Path -LiteralPath (Join-Path $project 'build\EtgMultiplayerMod.dll'))) {
    Check $false 'fixture compile skipped: product dll missing'
    $CompileFixture = $false
}
if ($CompileFixture) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $managed = Join-Path $game 'EtG_Data\Managed'
    $product = Join-Path $project 'build\EtgMultiplayerMod.dll'
    $refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll',
        'PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll','UnityEngine.ImageConversionModule.dll') |
        ForEach-Object { '-r:' + (Join-Path $managed $_) }
    $refs += @(('-r:' + (Join-Path $game 'BepInEx\core\BepInEx.dll')), ('-r:' + (Join-Path $game 'BepInEx\core\0Harmony.dll')), ('-r:' + $product))
    $sources = @(Get-Content -LiteralPath (Join-Path $tests 'r1-fixture-sources.txt') |
        Where-Object { $_ -and $_.Trim() } | ForEach-Object { Join-Path $tests $_.Trim() })
    $outDir = Join-Path $run 'compile'
    $null = New-Item -ItemType Directory -Path $outDir -Force
    $fixture = Join-Path $outDir 'EtgFourPlayerScenario.dll'
    try {
        $compile = & $csc -nologo -codepage:65001 -noconfig -nostdlib+ -target:library -langversion:5 "-out:$fixture" $sources @refs 2>&1
        $compileExit = $LASTEXITCODE
    } catch {
        $compileExit = 1
        $compile = @($_.Exception.Message)
    }
    $compile | Set-Content -LiteralPath (Join-Path $outDir 'fixture-compile.log') -Encoding UTF8
    Check ($compileExit -eq 0) 'fixture compiles (direct csc, same flags/refs as run_r1_dungeon)'
    $toolSources = @(
        (Join-Path $tests 'R1FaultEngine.cs'), (Join-Path $tests 'R1EventJournal.cs'),
        (Join-Path $tests 'TestDungeonSchema.cs'), (Join-Path $tests 'TestCaseCatalog.cs'),
        (Join-Path $tests 'TestCaseActions.cs'),
        (Join-Path $project 'tools\R1UdpFaultProxy.cs'), (Join-Path $project 'tools\R1FaultController.cs'),
        (Join-Path $project 'tools\R1InputValidation.cs'))
    $faultRuntime = Join-Path $outDir 'R1FaultRuntime.dll'
    try {
        $compile = & $csc -nologo -codepage:65001 -langversion:5 -target:library "-out:$faultRuntime" -r:System.Web.Extensions.dll $toolSources 2>&1
        $compileExit = $LASTEXITCODE
    } catch {
        $compileExit = 1
        $compile = @($_.Exception.Message)
    }
    $compile | Set-Content -LiteralPath (Join-Path $outDir 'fault-runtime-compile.log') -Encoding UTF8
    Check ($compileExit -eq 0) 'R1 fault runtime compiles'
}

[ordered]@{
    checks = $script:checks
    failures = $script:failures
    nativeUnityExecution = $false
    launchedProcesses = 0
    compileFixture = [bool]$CompileFixture
    behavior = -not $SkipBehavior
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding UTF8
$lines.Add("FRAME-WAIT-GUARD checks=$($script:checks) failures=$($script:failures) nativeUnityExecution=false $run")
$lines | Tee-Object -FilePath (Join-Path $run 'result.log') | Write-Output
if ($script:failures) { exit 1 }
exit 0
