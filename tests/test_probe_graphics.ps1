$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/probe-graphics-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$manifest = foreach ($name in @('RealPlayProbe.cs','run_real_play_probe.ps1','test_probe_graphics.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $out
    [pscustomobject]@{path=$name; sha256=(Get-FileHash -LiteralPath (Join-Path $out $name)).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $out 'RealPlayProbe.cs'))
$method = [regex]::Match($source, '(?ms)^    private static bool ProbeGraphicsMatches\([^)]*\).*?^    \}').Value
if (-not $method) { throw 'Graphics predicate missing.' }
$harness = @'
using System;
class Test {
__METHOD__
    static int Main() {
        int checks = 0;
        foreach (string threading in new [] {"default", "single", "unknown"})
        foreach (string backend in new [] {"native", "glcore", "unknown"})
        foreach (bool multi in new [] {false, true})
        foreach (string device in new [] {"Direct3D11", "OpenGLCore", "Null"}) {
            bool valid = (threading == "default" && backend == "native")
                || (threading == "single" && backend == "native" && !multi && device == "Direct3D11")
                || (backend == "glcore" && device == "OpenGLCore"
                    && (threading == "default" || (threading == "single" && !multi)));
            if (ProbeGraphicsMatches(threading, backend, multi, device) != valid) {
                Console.WriteLine("FAIL " + threading + "/" + backend + "/" + multi + "/" + device);
                return 1;
            }
            checks++;
        }
        Console.WriteLine("PROBE-GRAPHICS checks=" + checks); return 0;
    }
}
'@
$cs = Join-Path $out 'GraphicsTests.cs'
$exe = Join-Path $out 'GraphicsTests.exe'
[IO.File]::WriteAllText($cs, $harness.Replace('__METHOD__', $method))
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$exe" $cs
if ($LASTEXITCODE -ne 0) { throw 'Graphics fixture compile failed.' }
$log = @(& $exe)
if ($LASTEXITCODE -ne 0) { throw ($log -join "`n") }
$log | Set-Content -LiteralPath (Join-Path $out 'checks.log') -Encoding utf8
$runner = [IO.File]::ReadAllText((Join-Path $out 'run_real_play_probe.ps1'))
foreach ($required in @(
    "[ValidateSet('native','glcore')][string]`$GraphicsBackend = 'native'",
    "if (`$GraphicsBackend -eq 'glcore') { `$argsList += '-force-glcore' }",
    "'-etgm-graphics-backend',`$GraphicsBackend", 'graphicsBackend=$GraphicsBackend;',
    '$graphics.backendRequested -ne $GraphicsBackend', '$graphics.deviceType -ne $expectedDevice')) {
    if (-not $runner.Contains($required)) { throw "Graphics wiring missing: $required" }
}
[ordered]@{passed=$true; checks=54; wiringChecks=6; nativeUnityExecution=$false
    experience='Offline launch-contract regression; no gameplay FPS, network or stability evidence.'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "$($log -join ' ') wiring=6 $out"
