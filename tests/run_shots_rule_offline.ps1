# Offline gate for the shots visibility rule (tests/ShotsVisibilityAccounting.cs +
# tests/ShotsVisibilityCounterexamples.cs).  Both sources are plain .NET, so csc can compile them
# with a console Main and run every counterexample without starting the game - the same shape as
# tests/run_orphan_counterexamples.ps1.  This is the red-capable proof of the shots criteria:
# every mechanism class has a reading that MUST red, and the controls MUST stay green.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$out = Join-Path $env:TEMP 'shotsruleprobe'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$probe = Join-Path $out 'ShotsRuleProbeMain.cs'
$probeBody = @'
using System;
public static class ShotsRuleProbeMain
{
    private static int failures;
    public static int Main()
    {
        Action<string, bool> check = delegate(string what, bool ok)
        {
            if (!ok) { failures++; Console.WriteLine("RULE-CASE-FAIL " + what); }
        };
        ShotsVisibilityCounterexamples.Run(check);
        Console.WriteLine("SHOTS-RULE-PROBE failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
'@
[System.IO.File]::WriteAllText($probe, $probeBody, (New-Object System.Text.UTF8Encoding($false)))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @($probe, (Join-Path $project 'tests\ShotsVisibilityAccounting.cs'),
    (Join-Path $project 'tests\ShotsVisibilityCounterexamples.cs'))
$exe = Join-Path $out 'ShotsRuleProbe.exe'
$compile = & $csc -nologo -langversion:5 -codepage:65001 -out:$exe $sources 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Output 'SHOTS-RULE-PROBE COMPILE-FAIL'
    $compile | Select-Object -First 10
    exit 2
}
& $exe
$exit = $LASTEXITCODE
Write-Output ("SHOTS-RULE-PROBE EXIT=" + $exit)
exit $exit
