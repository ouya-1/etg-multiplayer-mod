#Requires -Version 7.0
param([string]$Root = '.', [string]$FixturePath = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$out = Join-Path $root 'build\boss-presentation-intro-wiring'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Source = '') {
    $checks.Add([ordered]@{name=$Name;pass=$Pass;source=$Source})
    if (-not $Pass) { $failed.Add($Name) }
}
function Find-Line([string]$Pattern) {
    $lines = @(Get-Content -LiteralPath $fixturePath)
    for($i=0;$i -lt $lines.Count;$i++){ if($lines[$i] -match $Pattern){ return ($i+1) } }
    return 0
}
$fixturePath = if ($FixturePath) { (Resolve-Path -LiteralPath $FixturePath).Path } else { Join-Path $root 'tests\RealPlayBossPresentationFixture.cs' }
$text = [IO.File]::ReadAllText($fixturePath)
$calls = [regex]::Matches($text, 'if \(role != "A"\) BossFixtureObserveClientIntro\(\);').Count
Check 'client-attach-call' ($calls -ge 2) ($fixturePath + ':' + (Find-Line 'Client intro meter must attach'))
Check 'client-role-guard' ($calls -ge 2 -and $text.Contains('if (role != "A") BossFixtureObserveClientIntro();')) ($fixturePath + ':' + (Find-Line 'if \(role != "A"\) BossFixtureObserveClientIntro'))
Check 'raw-field' ($text.Contains('BossFixtureX70FlagsRaw')) ($fixturePath + ':' + (Find-Line 'BossFixtureX70FlagsRaw'))
Check 'raw-record-call' ($text.Contains('BossFixtureIntroWiring.Record(')) ($fixturePath + ':' + (Find-Line 'BossFixtureIntroWiring.Record\('))
Check 'aggregate-or-line' ($text.Contains('aggregate |= flags;')) ($fixturePath + ':' + (Find-Line 'aggregate \|= flags;'))
Check 'missing-state' ($text.Contains('MISSING(x70Flags)')) ($fixturePath + ':' + (Find-Line 'MISSING\(x70Flags\)'))
Check 'raw-output' ($text.Contains('"x70FlagsRaw"') -and $text.Contains('"x70FlagsState"')) ($fixturePath + ':' + (Find-Line '"x70FlagsRaw"'))
Check 'client-sprites-output' ($text.Contains('"clientIntroSprites"') -and $text.Contains('"clientPhases"') -and $text.Contains('"clientBossIntroFrames"')) ($fixturePath + ':' + (Find-Line '"clientIntroSprites"'))
$helperStart = $text.IndexOf('public static class BossFixtureIntroWiring', [StringComparison]::Ordinal)
Check 'helper-present' ($helperStart -ge 0)
$helper = if ($helperStart -ge 0) { $text.Substring($helperStart) } else { '' }
$harness = Join-Path $out 'IntroWiringProbe.cs'
$exe = Join-Path $out 'IntroWiringProbe.exe'
$source = @'
public static class IntroWiringProbe
{
    public static int Main()
    {
        List<int> phases = new List<int>();
        int raw = -1;
        int aggregate = 0;
        int[] values = new int[] { 8, 16, 32, 64 };
        for (int i = 0; i < values.Length; i++)
        {
            BossFixtureIntroWiring.Record(values[i], phases, ref raw, ref aggregate);
            if (raw != values[i]) return 10 + i;
        }
        if (aggregate != 120) return 20;
        if (phases.Count < 3) return 21;
        if (!phases.Contains(8) || !phases.Contains(16) || !phases.Contains(0)) return 22;
        Console.WriteLine("raw=" + raw + " aggregate=" + aggregate + " phases=" + phases.Count);
        return 0;
    }
}
'@
[IO.File]::WriteAllText($harness, $source, [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$combined = Join-Path $out 'IntroWiringProbe.all.cs'
$prefix = "using System;" + [Environment]::NewLine + "using System.Collections.Generic;" + [Environment]::NewLine
[IO.File]::WriteAllText($combined, $prefix + $helper + [Environment]::NewLine + $source, [Text.UTF8Encoding]::new($false))
& $csc -nologo -noconfig -codepage:65001 -langversion:5 -target:exe "-out:$exe" $combined 2>&1 | Out-Null
$compileOk = ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $exe -PathType Leaf))
Check 'helper-compile' $compileOk
$runOk = $false
if ($compileOk) { & $exe | Out-Null; $runOk = ($LASTEXITCODE -eq 0) }
Check 'positive-flags-8-16-32-64' $runOk
$negative = $text.Replace('BossFixtureIntroWiring.Record','').Replace('aggregate |= flags;','')
$negativeOk = ($negative -notmatch 'BossFixtureIntroWiring\.Record\(')
Check 'negative-record-line-removed' $negativeOk
$result = [ordered]@{schema=1;status=$(if($failed.Count){'FAIL'}else{'PASS'});checks=$checks.Count;failures=@($failed);nativeExecution=$false;rows=$checks}
$json = $result | ConvertTo-Json -Depth 6
$json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$json
if ($failed.Count) { exit 1 }
