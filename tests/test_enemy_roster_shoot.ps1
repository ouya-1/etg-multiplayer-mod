# #370：执行真实普通枪击终局分支和现役协程栈的 CLR 回归，不加载 Unity，不代原生枪击/30秒计时。
param([string]$RepoRoot = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = if ($RepoRoot) { $RepoRoot } else { Split-Path -Parent $PSScriptRoot }
$rosterPath = Join-Path $project 'tests\RealPlayEnemyRoster.cs'
$probePath = Join-Path $project 'tests\RealPlayProbe.cs'
$roster = [IO.File]::ReadAllText($rosterPath)
$probe = [IO.File]::ReadAllText($probePath)
$branch = [regex]::Matches($roster, '(?ms)                if \(dead\) killed\+\+;\r?\n                else\r?\n                \{\r?\n                    Log\("ROSTER-SHOOT-FAIL.*?^                \}')
$pump = [regex]::Matches($probe, '(?ms)        Stack<IEnumerator> stack = new Stack<IEnumerator>\(\);.*?        Finish\("PASS real play"\);')
if ($branch.Count -ne 1 -or $pump.Count -ne 1) { throw 'Shoot terminal or coroutine pump slice is not unique' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\enemy-roster-shoot-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a fresh test output directory' }
[void](New-Item -ItemType Directory -Path $OutputDirectory)
$sourcePath = Join-Path $OutputDirectory 'EnemyRosterShootTests.cs'
$exePath = Join-Path $OutputDirectory 'EnemyRosterShootTests.exe'
# 仅为切片提供日志、计数与父协程形状；不模拟 HealthHaver、碰撞、扳机、Unity 时间或死亡副作用。
$source = @'
using System;
using System.Collections;
using System.Collections.Generic;

public sealed class EnemyRosterShootTests
{
    private bool terminalDead, progressionPassed;
    private string result = "";
    private void Log(string text) { Console.WriteLine(text); }
    private static uint EnemyRosterClock() { return 0; }
    private void Finish(string text) { result = text; }
    private IEnumerator DrainProbeCaptures() { yield break; }
    private IEnumerator Run()
    {
        yield return Branch(terminalDead);
        progressionPassed = true;
    }
    private IEnumerator Branch(bool dead)
    {
        int killed = 0, i = 0, combatShots = 0, combatHits = 0;
        string[] guids = new[] { "test-guid" };
__TERMINAL__
        yield return killed;
    }
    private IEnumerator Pump()
    {
__PUMP__
    }
    public static int Main()
    {
        int failures = 0;
        var negative = new EnemyRosterShootTests();
        IEnumerator pump = negative.Pump();
        while (pump.MoveNext()) { }
        bool failed = negative.result.StartsWith("FAIL ", StringComparison.Ordinal)
            && !negative.progressionPassed;
        Console.WriteLine("NO-NATURAL-DEATH result=" + negative.result.Split('\n')[0]
            + " progressionPassed=" + negative.progressionPassed);
        if (!failed) { failures++; Console.WriteLine("FAIL no-natural-death-must-stop-parent"); }
        var positive = new EnemyRosterShootTests { terminalDead = true };
        pump = positive.Pump();
        while (pump.MoveNext()) { }
        bool passed = positive.result == "PASS real play" && positive.progressionPassed;
        Console.WriteLine("NATURAL-DEATH result=" + positive.result
            + " progressionPassed=" + positive.progressionPassed);
        if (!passed) { failures++; Console.WriteLine("FAIL real-death-must-complete-parent"); }
        Console.WriteLine("ENEMY-ROSTER-SHOOT checks=2 failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
'@
$source = $source.Replace('__TERMINAL__', $branch[0].Value).Replace('__PUMP__', $pump[0].Value)
[IO.File]::WriteAllText($sourcePath, $source, [Text.UTF8Encoding]::new($false))
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
"SOURCE_ROSTER=$rosterPath"
"SOURCE_PUMP=$probePath"
"SCOPE=CLR terminal fragment and current coroutine stack; no Unity, no timing or gun simulation"
& $csc -nologo -noconfig -langversion:5 -target:exe "-r:$(Join-Path (Split-Path -Parent $csc) 'System.dll')" "-out:$exePath" $sourcePath
if ($LASTEXITCODE -ne 0) { throw 'SHOOT_TERMINAL_COMPILE_FAILED' }
& $exePath
if ($LASTEXITCODE -ne 0) { throw 'SHOOT_TERMINAL_TEST_FAILED' }
