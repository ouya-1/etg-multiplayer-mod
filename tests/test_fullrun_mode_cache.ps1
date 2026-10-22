param(
    # Offline evidence root; default is this repository's build/lane-293-b1. The gate refuses any
    # other root so every artifact this lane writes stays inside its evidence directory.
    [string]$EvidenceRoot = '',
    # Optional: the result.json produced by tests/test_realplay_probe_arg_cache.ps1 (G1). When given,
    # the a1 regression receipt is re-asserted here (checks==129, providerCalls==1, mutantKilled==true).
    [string]$A1ResultPath = ''
)

# Offline gate for #293 b1: FullRunMode/CombatResponseMode are resolved once in Awake and read as
# plain bool fields afterwards. The gate checks the input contract, the one-time assignment, the
# getter shape, a counting positive control (one parse, arbitrarily many reads), two mutation
# negative controls and the per-frame site inventory. It never launches the game, never loads the
# plugin, never builds the product and never writes tests/ or src/.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$repo = Split-Path -Parent $PSScriptRoot
if (-not $EvidenceRoot) { $EvidenceRoot = Join-Path $repo 'build/lane-293-b1' }
$evidence = [IO.Path]::GetFullPath($EvidenceRoot).TrimEnd([char[]]@([char]'\', [char]'/'))
$suffix = [IO.Path]::Combine('build', 'lane-293-b1')
if (-not $evidence.EndsWith($suffix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "EvidenceRoot must end with '$suffix': $evidence"
}
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$nonce = [guid]::NewGuid().ToString('N').Substring(0, 8)
$out = [IO.Path]::GetFullPath((Join-Path $evidence ("fullrun-mode-cache-$stamp-$nonce")))
if (-not $out.StartsWith($evidence + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output is not a child of EvidenceRoot: $out"
}
if (Test-Path -LiteralPath $out) { throw "Output already exists: $out" }
$null = New-Item -ItemType Directory -Path $out
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs

# Frozen identity of this lane (recorded in result.json; not used to decide the offline verdict).
$laneName = '293-b1'
$ticket = 293
$epoch = 3
$productHash = '54EB31AA07A9F13DE8548F760EB3030B7102EDA30B3FD6792D80451566930341'
$wireRevision = 139
$argBlockShaExpected = '9824842566C717E631EBC44115743E31436C834E3F103E860DFCD78690F2B394'
$script:gateChecks = 0

$manifest = foreach ($item in @(
    @{ name = 'RealPlayProbe.cs'; path = (Join-Path $PSScriptRoot 'RealPlayProbe.cs') },
    @{ name = 'RealPlayFullRun.cs'; path = (Join-Path $PSScriptRoot 'RealPlayFullRun.cs') },
    @{ name = 'RealPlayCombatResponse.cs'; path = (Join-Path $PSScriptRoot 'RealPlayCombatResponse.cs') },
    @{ name = 'RealPlayBossRush.cs'; path = (Join-Path $PSScriptRoot 'RealPlayBossRush.cs') },
    @{ name = 'RealPlayCombat.cs'; path = (Join-Path $PSScriptRoot 'RealPlayCombat.cs') },
    @{ name = 'test_fullrun_mode_cache.ps1'; path = $PSCommandPath }
)) {
    $destination = Join-Path $inputs $item.name
    Copy-Item -LiteralPath $item.path -Destination $destination
    [ordered]@{
        name = $item.name
        source = $item.path
        sha256 = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
        bytes = (Get-Item -LiteralPath $destination).Length
    }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8NoBOM

$probeText = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProbe.cs'))
$fullRunText = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayFullRun.cs'))
$responseText = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombatResponse.cs'))
$bossRushText = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayBossRush.cs'))
$combatText = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombat.cs'))
$fileText = @{
    'RealPlayProbe.cs' = $probeText
    'RealPlayFullRun.cs' = $fullRunText
    'RealPlayCombatResponse.cs' = $responseText
    'RealPlayBossRush.cs' = $bossRushText
    'RealPlayCombat.cs' = $combatText
}

function Assert-Input([bool]$criterion, [string]$label) {
    if (-not $criterion) { throw "FAIL_INPUT_CONTRACT $label" }
    $script:gateChecks++
}

function Get-MaskedCode([string]$text) {
    # Minimal C# lexer: comments and string/char literals become spaces, code and newlines stay.
    $chars = $text.ToCharArray()
    $n = $chars.Length
    $lf = [char]10
    $cr = [char]13
    $i = 0
    while ($i -lt $n) {
        $c = $chars[$i]
        if ($c -eq [char]'/' -and $i + 1 -lt $n -and $chars[$i + 1] -eq [char]'/') {
            while ($i -lt $n -and $chars[$i] -ne $lf) {
                if ($chars[$i] -ne $lf -and $chars[$i] -ne $cr) { $chars[$i] = [char]' ' }
                $i++
            }
        } elseif ($c -eq [char]'/' -and $i + 1 -lt $n -and $chars[$i + 1] -eq [char]'*') {
            $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2
            while ($i -lt $n) {
                if ($chars[$i] -eq [char]'*' -and $i + 1 -lt $n -and $chars[$i + 1] -eq [char]'/') {
                    $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2; break
                }
                if ($chars[$i] -ne $lf -and $chars[$i] -ne $cr) { $chars[$i] = [char]' ' }
                $i++
            }
        } elseif ($c -eq [char]'@' -and $i + 1 -lt $n -and $chars[$i + 1] -eq [char]'"') {
            $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2
            while ($i -lt $n) {
                if ($chars[$i] -eq [char]'"') {
                    if ($i + 1 -lt $n -and $chars[$i + 1] -eq [char]'"') {
                        $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2; continue
                    }
                    $chars[$i] = [char]' '; $i++; break
                }
                if ($chars[$i] -ne $lf -and $chars[$i] -ne $cr) { $chars[$i] = [char]' ' }
                $i++
            }
        } elseif ($c -eq [char]'"' -or $c -eq [char]"'") {
            $quote = $c
            $chars[$i] = [char]' '; $i++
            while ($i -lt $n) {
                if ($chars[$i] -eq [char]'\') {
                    $chars[$i] = [char]' '
                    if ($i + 1 -lt $n -and $chars[$i + 1] -ne $lf) { $chars[$i + 1] = [char]' ' }
                    $i += 2; continue
                }
                if ($chars[$i] -eq $quote) { $chars[$i] = [char]' '; $i++; break }
                if ($chars[$i] -ne $lf -and $chars[$i] -ne $cr) { $chars[$i] = [char]' ' }
                $i++
            }
        } else {
            $i++
        }
    }
    return (-join $chars)
}

function Get-StringSha256([string]$text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Get-MethodBody([string]$text, [string]$signature) {
    $at = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($at -lt 0) { return $null }
    $open = $text.IndexOf([char]'{', $at)
    if ($open -lt 0) { return $null }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq [char]'{') { $depth++ }
        elseif ($text[$i] -eq [char]'}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($at, $i - $at + 1) }
        }
    }
    return $null
}

function Get-AnchorLine([string]$text, [string]$anchor) {
    $at = $text.IndexOf($anchor, [StringComparison]::Ordinal)
    if ($at -lt 0) { return -1 }
    return (($text.Substring(0, $at) -split [char]10).Count)
}

function New-ModeCacheHarness([string]$fullRunGetterLine, [string]$responseGetterLine) {
    $header = @'
using System;

public sealed class ModeCacheHarness
{
    public static string[] Args;
    public static int Calls;
    private static int checks;
    private static string[] ReadArgs() { Calls++; return Args; }

'@
    $arg = @'
    private string Arg(string name)
    {
        string[] args = ReadArgs();
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }

'@
    $awake = @'
    public void AwakeModeCache()
    {
'@
    $main = @'

    private static string OldArg(string[] argv, string name)
    {
        int at = Array.IndexOf(argv, name);
        return at >= 0 && at + 1 < argv.Length ? argv[at + 1] : null;
    }

    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++;
    }

    public static int Main()
    {
        try
        {
            string[][] argvs = new string[][] {
                new string[] { "prog" },
                new string[] { "prog", "-etgm-real-full-run", "true", "-etgm-combat-response", "true" },
                new string[] { "prog", "-etgm-real-full-run", "false", "-etgm-combat-response", "0" },
                new string[] { "prog", "-etgm-real-full-run", "true" },
                new string[] { "prog", "-etgm-combat-response", "true" },
                new string[] { "prog", "-etgm-real-full-run", "true", "-etgm-real-full-run", "false", "-etgm-combat-response", "true" }
            };
            for (int i = 0; i < argvs.Length; i++)
            {
                Args = argvs[i];
                Calls = 0;
                ModeCacheHarness probe = new ModeCacheHarness();
                probe.AwakeModeCache();
                Check(Calls == 2, "awake providerCalls=" + Calls + " expected 2 argv=" + i);
                Check(probe.FullRunMode == (OldArg(argvs[i], "-etgm-real-full-run") == "true"), "fullRunMode oracle argv=" + i);
                Check(probe.CombatResponseMode == (OldArg(argvs[i], "-etgm-combat-response") == "true"), "combatResponseMode oracle argv=" + i);
            }

            string[] live = new string[] { "prog", "-etgm-real-full-run", "true", "-etgm-combat-response", "true" };
            Args = live;
            Calls = 0;
            ModeCacheHarness q = new ModeCacheHarness();
            q.AwakeModeCache();
            Check(Calls == 2, "frame awake providerCalls=" + Calls + " expected 2");
            int modeStart = Calls;
            int modeOk = 0;
            for (int frame = 0; frame < 60; frame++)
                for (int site = 0; site < 24; site++)
                {
                    bool value = q.FullRunMode;
                    if (site % 3 == 0) value = !value;
                    if (value == (site % 3 != 0)) modeOk++;
                }
            int modeCalls = Calls - modeStart;
            int responseStart = Calls;
            int responseOk = 0;
            for (int frame = 0; frame < 60; frame++)
                for (int site = 0; site < 24; site++)
                {
                    bool value = q.CombatResponseMode;
                    if (site % 4 == 0) value = !value;
                    if (value == (site % 4 != 0)) responseOk++;
                }
            int responseCalls = Calls - responseStart;
            Check(modeOk == 1440, "fullRunMode frame values=" + modeOk + " expected 1440");
            Check(responseOk == 1440, "combatResponseMode frame values=" + responseOk + " expected 1440");
            Check(modeCalls == 0, "fullRunMode reads=" + (1 + modeCalls) + " expected 1");
            Check(responseCalls == 0, "combatResponseMode reads=" + (1 + responseCalls) + " expected 1");
            Check(Calls == 2, "providerCalls=" + Calls + " expected 2");
            Console.WriteLine("PASS " + checks + " checks; providerCalls=" + Calls + "; mode=1; response=1");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error.Message);
            return 1;
        }
    }
}
'@
    return $header + $script:fullRunFieldLine + [char]10 + $script:responseFieldLine + [char]10 + [char]10 +
        $arg + $fullRunGetterLine + [char]10 + $responseGetterLine + [char]10 + [char]10 +
        $awake + $script:awakeModeLine + [char]10 + $script:awakeResponseLine + [char]10 + "    }" + $main
}

function Invoke-Compile([string]$name, [string]$source) {
    $cs = Join-Path $out "$name.cs"
    $exe = Join-Path $out "$name.exe"
    [IO.File]::WriteAllText($cs, $source, [Text.UTF8Encoding]::new($false))
    $compileLog = Join-Path $out "$name.compile.log"
    $compileOut = @(& $csc -nologo -utf8output -langversion:5 -target:exe "-out:$exe" $cs 2>&1)
    $code = $LASTEXITCODE
    $compileOut | Set-Content -LiteralPath $compileLog -Encoding utf8NoBOM
    if ($code -ne 0) { throw "FAIL_FIXTURE $name compile exit=$code log=$compileLog" }
    return $exe
}

function Invoke-Harness([string]$name, [string]$exe) {
    $runLog = Join-Path $out "$name.run.log"
    $runOut = @(& $exe 2>&1)
    $code = $LASTEXITCODE
    $runOut | Set-Content -LiteralPath $runLog -Encoding utf8NoBOM
    return [pscustomobject]@{ name = $name; code = $code; lines = $runOut; log = $runLog }
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$harnessChecks = $null
$providerCalls = $null
$sites = @()
$a1Regression = $null

try {
    if (-not (Test-Path -LiteralPath $csc)) { throw "FAIL_FIXTURE csc missing: $csc" }

    # ---- S0 input contract: the a1 Arg cache block is byte-identical to the accepted a1 record ----
    $cacheFields = [regex]::Matches($probeText, '(?m)^    private static string\[\] commandLineArgs;\r?$')
    Assert-Input ($cacheFields.Count -eq 1) "commandLineArgs field matches=$($cacheFields.Count) expected 1"
    $argSignature = '    private string Arg(string name)'
    $argAt = $probeText.IndexOf($argSignature, [StringComparison]::Ordinal)
    Assert-Input ($argAt -ge 0) 'Arg signature missing'
    Assert-Input ($probeText.IndexOf($argSignature, $argAt + 1, [StringComparison]::Ordinal) -lt 0) 'duplicate Arg signature'
    Assert-Input ($cacheFields[0].Index -lt $argAt) 'cache field must precede Arg'
    $open = $probeText.IndexOf([char]'{', $argAt)
    $depth = 0
    $argEnd = -1
    for ($i = $open; $i -lt $probeText.Length; $i++) {
        $c = $probeText[$i]
        if ($c -eq [char]'{') { $depth++ }
        elseif ($c -eq [char]'}') {
            $depth--
            if ($depth -eq 0) { $argEnd = $i; break }
        }
    }
    Assert-Input ($argEnd -gt 0) 'unclosed Arg block'
    $argText = $probeText.Substring($argAt, $argEnd - $argAt + 1)
    $argSha = Get-StringSha256 $argText
    Assert-Input ($argSha -ceq $argBlockShaExpected) "Arg block sha256=$argSha expected $argBlockShaExpected"
    Assert-Input ($argText.Contains('Array.IndexOf(args, name)')) 'Arg lost Array.IndexOf(args, name)'
    Assert-Input (([regex]::Matches($argText, 'Environment\.GetCommandLineArgs\(\)')).Count -eq 1) 'Arg must hold exactly one Environment.GetCommandLineArgs()'
    Assert-Input (-not $argText.Contains('-etgm-real-full-run')) 'Arg block must not read the full-run switch'
    Assert-Input (-not $argText.Contains('-etgm-combat-response')) 'Arg block must not read the combat-response switch'

    # ---- S1 one-time assignment in Awake, before InstallCombatProbe() ----
    $awake = [regex]::Match($probeText, "(?ms)^    private void Awake\(\).*?^    \}").Value
    Assert-Input ($awake.Length -gt 0) 'Awake body missing'
    $awakeMode = [regex]::Matches($probeText, '(?m)^        fullRunMode = Arg\("-etgm-real-full-run"\) == "true";$')
    $awakeResponse = [regex]::Matches($probeText, '(?m)^        combatResponseMode = Arg\("-etgm-combat-response"\) == "true";$')
    Assert-Input ($awakeMode.Count -eq 1) "fullRunMode assignment matches=$($awakeMode.Count) expected 1"
    Assert-Input ($awakeResponse.Count -eq 1) "combatResponseMode assignment matches=$($awakeResponse.Count) expected 1"
    Assert-Input ($awake.Contains($awakeMode[0].Value)) 'fullRunMode assignment must be inside Awake'
    Assert-Input ($awake.Contains($awakeResponse[0].Value)) 'combatResponseMode assignment must be inside Awake'
    $installAt = $probeText.IndexOf('        InstallCombatProbe();', [StringComparison]::Ordinal)
    Assert-Input ($installAt -gt 0) 'InstallCombatProbe() call missing'
    Assert-Input ($awakeMode[0].Index -lt $installAt) 'fullRunMode must be resolved before InstallCombatProbe()'
    Assert-Input ($awakeResponse[0].Index -lt $installAt) 'combatResponseMode must be resolved before InstallCombatProbe()'
    Assert-Input (([regex]::Matches($probeText, 'Arg\("-etgm-real-full-run"\)')).Count -eq 1) 'probe must read the full-run switch exactly once (Awake)'
    Assert-Input (([regex]::Matches($probeText, 'Arg\("-etgm-combat-response"\)')).Count -eq 1) 'probe must read the combat-response switch exactly once (Awake)'
    Assert-Input (([regex]::Matches($probeText, 'fullRunMode\s*=')).Count -eq 1) 'fullRunMode must be assigned exactly once in RealPlayProbe.cs'
    Assert-Input (([regex]::Matches($probeText, 'combatResponseMode\s*=')).Count -eq 1) 'combatResponseMode must be assigned exactly once in RealPlayProbe.cs'
    # The probe-clock and capture-profile gates both require this exact Awake tail.
    Assert-Input ($awake.EndsWith("        probeClockInitialized = true;" + [char]10 + "    }") -or $awake.EndsWith("        probeClockInitialized = true;" + [char]13 + [char]10 + "    }")) 'Awake tail (probeClockInitialized) changed'

    # ---- S2 getter shape: plain field reads, a1 switch reads gone from both partial files ----
    $fullRunFieldMatches = [regex]::Matches($fullRunText, '(?m)^    private bool fullRunMode;$')
    $fullRunGetterMatches = [regex]::Matches($fullRunText, '(?m)^    private bool FullRunMode \{ get \{ return fullRunMode; \} \}$')
    $responseFieldMatches = [regex]::Matches($responseText, '(?m)^    private bool combatResponseMode;$')
    $responseGetterMatches = [regex]::Matches($responseText, '(?m)^    private bool CombatResponseMode \{ get \{ return combatResponseMode; \} \}$')
    Assert-Input ($fullRunFieldMatches.Count -eq 1) "fullRunMode field matches=$($fullRunFieldMatches.Count) expected 1"
    Assert-Input ($fullRunGetterMatches.Count -eq 1) "FullRunMode getter matches=$($fullRunGetterMatches.Count) expected 1"
    Assert-Input ($responseFieldMatches.Count -eq 1) "combatResponseMode field matches=$($responseFieldMatches.Count) expected 1"
    Assert-Input ($responseGetterMatches.Count -eq 1) "CombatResponseMode getter matches=$($responseGetterMatches.Count) expected 1"
    Assert-Input (-not $fullRunGetterMatches[0].Value.Contains('Arg(')) 'FullRunMode getter must not call Arg'
    Assert-Input (-not $responseGetterMatches[0].Value.Contains('Arg(')) 'CombatResponseMode getter must not call Arg'
    Assert-Input (([regex]::Matches($fullRunText, 'Arg\("-etgm-real-full-run"\)')).Count -eq 0) 'RealPlayFullRun.cs must not read the full-run switch'
    Assert-Input (([regex]::Matches($responseText, 'Arg\("-etgm-combat-response"\)')).Count -eq 0) 'RealPlayCombatResponse.cs must not read the combat-response switch'
    # Existing gates extract these two neighbours verbatim; b1 must not change them.
    Assert-Input (([regex]::Matches($fullRunText, '(?m)^    private string FullRunRouteName \{ get \{ return Arg\("-etgm-real-route"\) \?\? "Mainline"; \} \}$')).Count -eq 1) 'FullRunRouteName getter changed (test_fullrun_navigation.ps1:64 extraction)'
    $stageFieldCount = ([regex]::Matches($fullRunText, '(?m)^    private (?:string FullRunRouteName|readonly Dictionary<int, string> fullRunStageStatus).*$')).Count
    Assert-Input ($stageFieldCount -eq 2) "navigation stage-field extraction matches=$stageFieldCount expected 2"
    Assert-Input (([regex]::Matches($bossRushText, '(?m)^    private bool FullRunBossRush \{ get \{ return FullRunMode && FullRunRouteName == "BossRush"; \} \}$')).Count -eq 1) 'FullRunBossRush getter changed (test_bossrush_probe.ps1 mutation anchor)'
    Assert-Input (([regex]::Matches($bossRushText, 'Arg\("-etgm-bossrush-skip-payment"\) == "true"')).Count -eq 1) 'FullRunRushSkipPayment anchor changed (test_bossrush_probe.ps1:108)'

    # ---- S3/S4 harness: extracted field + getter + Awake statements with a counting provider ----
    $script:fullRunFieldLine = $fullRunFieldMatches[0].Value
    $script:fullRunGetterLine = $fullRunGetterMatches[0].Value
    $script:responseFieldLine = $responseFieldMatches[0].Value
    $script:responseGetterLine = $responseGetterMatches[0].Value
    $script:awakeModeLine = $awakeMode[0].Value
    $script:awakeResponseLine = $awakeResponse[0].Value
    $mutantModeGetter = '    private bool FullRunMode { get { return Arg("-etgm-real-full-run") == "true"; } }'
    $mutantResponseGetter = '    private bool CombatResponseMode { get { return Arg("-etgm-combat-response") == "true"; } }'

    $normalExe = Invoke-Compile 'mode-cache-current' (New-ModeCacheHarness $script:fullRunGetterLine $script:responseGetterLine)
    $normal = Invoke-Harness 'mode-cache-current' $normalExe
    $normalText = (@($normal.lines) | ForEach-Object { [string]$_ }) -join [char]10
    if ($normal.code -ne 0) { throw "OFFLINE_FAIL current harness exit=$($normal.code): $normalText" }
    $pass = [regex]::Match($normalText, 'PASS (\d+) checks; providerCalls=(\d+); mode=1; response=1')
    if (-not $pass.Success) { throw "OFFLINE_FAIL missing PASS line: $normalText" }
    $harnessChecks = [int]$pass.Groups[1].Value
    $providerCalls = [int]$pass.Groups[2].Value
    if ($providerCalls -ne 2) { throw "OFFLINE_FAIL providerCalls=$providerCalls expected 2 (one per flag)" }

    $mutants = @(
        [ordered]@{ name = 'fullrun-mode-getter'; getter = $mutantModeGetter; expected = 'FAIL fullRunMode reads=\d+ expected 1' },
        [ordered]@{ name = 'combat-response-getter'; getter = $mutantResponseGetter; expected = 'FAIL combatResponseMode reads=\d+ expected 1' }
    )
    $mutantResults = @()
    foreach ($mutant in $mutants) {
        $modeGetter = if ($mutant.name -eq 'fullrun-mode-getter') { $mutant.getter } else { $script:fullRunGetterLine }
        $responseGetter = if ($mutant.name -eq 'combat-response-getter') { $mutant.getter } else { $script:responseGetterLine }
        $exe = Invoke-Compile $mutant.name (New-ModeCacheHarness $modeGetter $responseGetter)
        $result = Invoke-Harness $mutant.name $exe
        $text = (@($result.lines) | ForEach-Object { [string]$_ }) -join [char]10
        if ($result.code -eq 0) { throw "FAIL_FIXTURE mutant $($mutant.name) escaped: reads stayed 1" }
        if ($text -notmatch $mutant.expected) { throw "FAIL_FIXTURE mutant $($mutant.name) failed unexpectedly: $text" }
        $mutantResults += [ordered]@{ name = $mutant.name; exitCode = $result.code; expected = $mutant.expected; log = $result.log }
    }

    # ---- S5 per-frame site inventory, anchored by unique text (no bare pre-change line numbers) ----
    $siteTable = @(
        @{ name = 'probe-dispatch-presentation'; file = 'RealPlayProbe.cs'; anchor = '        ObserveFullRunBossPresentation();' },
        @{ name = 'probe-dispatch-rush'; file = 'RealPlayProbe.cs'; anchor = '        ObserveFullRunRushFrames();' },
        @{ name = 'probe-dispatch-exit'; file = 'RealPlayProbe.cs'; anchor = '        ObserveFullRunBossExit();' },
        @{ name = 'probe-awake-mode'; file = 'RealPlayProbe.cs'; anchor = '        fullRunMode = Arg("-etgm-real-full-run") == "true";' },
        @{ name = 'probe-awake-response'; file = 'RealPlayProbe.cs'; anchor = '        combatResponseMode = Arg("-etgm-combat-response") == "true";' },
        @{ name = 'probe-install-combat'; file = 'RealPlayProbe.cs'; anchor = '        InstallCombatProbe();' },
        @{ name = 'fullrun-field'; file = 'RealPlayFullRun.cs'; anchor = '    private bool fullRunMode;' },
        @{ name = 'fullrun-getter'; file = 'RealPlayFullRun.cs'; anchor = '    private bool FullRunMode { get { return fullRunMode; } }' },
        @{ name = 'fullrun-route-getter'; file = 'RealPlayFullRun.cs'; anchor = '    private string FullRunRouteName { get { return Arg("-etgm-real-route") ?? "Mainline"; } }' },
        @{ name = 'fullrun-prefix-guard'; file = 'RealPlayFullRun.cs'; anchor = '        if (p == null || !p.FullRunMode || !p.combatActive || __instance != p.combatPlayer' },
        @{ name = 'fullrun-boss-presentation-guard'; file = 'RealPlayFullRun.cs'; anchor = '        if (!FullRunMode || mod == null || trace == null || fullRunPresentationError' },
        @{ name = 'fullrun-boss-exit-guard'; file = 'RealPlayFullRun.cs'; anchor = '        if (!FullRunMode || exit == null || trace == null || exit.snapshots >= 40' },
        @{ name = 'fullrun-throne-guard'; file = 'RealPlayFullRun.cs'; anchor = '        if (!FullRunMode || role != "A" || phase != "walk" || enemies != 0' },
        @{ name = 'bossrush-getter'; file = 'RealPlayBossRush.cs'; anchor = '    private bool FullRunBossRush { get { return FullRunMode && FullRunRouteName == "BossRush"; } }' },
        @{ name = 'response-field'; file = 'RealPlayCombatResponse.cs'; anchor = '    private bool combatResponseMode;' },
        @{ name = 'response-getter'; file = 'RealPlayCombatResponse.cs'; anchor = '    private bool CombatResponseMode { get { return combatResponseMode; } }' },
        @{ name = 'victory-input-call'; file = 'RealPlayCombat.cs'; anchor = '            if (FullRunRushVictoryOwnsInput(room))' },
        @{ name = 'combat-loop-mode-guard'; file = 'RealPlayCombat.cs'; anchor = '            if (FullRunMode && !clearedBossRevisit && FullRunCoopRoomPending(room)' },
        @{ name = 'combat-loop-response-guard'; file = 'RealPlayCombat.cs'; anchor = '            if (CombatResponseMode && floor <= 2 && !combatResponseFloors.Contains(floor)' },
        @{ name = 'combat-loop-room-clear'; file = 'RealPlayCombat.cs'; anchor = '            if (FullRunMode) clear = FullRunRoomClear(enemies, room.IsSealed,' },
        @{ name = 'walk-loop-goal'; file = 'RealPlayCombat.cs'; anchor = '        Vector2 nextGoal = FullRunMode ? FullRunBossWalkGoal(room, goal) : goal;' },
        @{ name = 'combat-tick-hold-branch'; file = 'RealPlayCombat.cs'; regex = '(?m)^            // FullRunMode keeps CombatTargetGoal alone\.\r?\n            if \(!FullRunMode\)$' },
        @{ name = 'target-goal-approach'; file = 'RealPlayCombat.cs'; anchor = 'approach = FullRunMode && (!CombatClearLine(here, aim) || distance > 10f);' },
        @{ name = 'target-goal-hold'; file = 'RealPlayCombat.cs'; anchor = '        if (FullRunMode && !approach && Vector2.Distance(here, goal) < 0.7f)' },
        @{ name = 'move-to-trace'; file = 'RealPlayCombat.cs'; anchor = 'bool tracePath = FullRunMode && now >= combatMoveLogAt;' },
        @{ name = 'vote-retarget'; file = 'RealPlayCombat.cs'; anchor = 'combatRetargetAt = now + (FullRunMode ? 0f : c_combatRetargetInterval);' },
        @{ name = 'select-target'; file = 'RealPlayCombat.cs'; anchor = '        if (FullRunMode) return count > 0 ? near[0] : null;' }
    )
    foreach ($site in $siteTable) {
        $text = $fileText[$site.file]
        if ($site.ContainsKey('regex')) {
            $siteMatches = [regex]::Matches($text, $site.regex)
            Assert-Input ($siteMatches.Count -eq 1) "site $($site.name) matches=$($siteMatches.Count) expected 1 in $($site.file)"
            $ifAt = $siteMatches[0].Value.IndexOf('if (!FullRunMode)', [StringComparison]::Ordinal)
            $line = (($text.Substring(0, $siteMatches[0].Index + $ifAt) -split [char]10).Count)
            $sites += [ordered]@{ name = $site.name; file = $site.file; line = $line; pattern = $site.regex }
        } else {
            $hits = ([regex]::Matches($text, [regex]::Escape($site.anchor))).Count
            Assert-Input ($hits -eq 1) "site $($site.name) matches=$hits expected 1 in $($site.file)"
            $sites += [ordered]@{ name = $site.name; file = $site.file; line = (Get-AnchorLine $text $site.anchor); anchor = $site.anchor }
        }
    }

    # Masked-code counts: comments and string literals cannot satisfy a per-frame site.
    $combatTick = Get-MethodBody $combatText 'private void CombatTick('
    Assert-Input ($null -ne $combatTick) 'CombatTick body missing'
    $combatTickMasked = Get-MaskedCode $combatTick
    $tickModeReads = ([regex]::Matches($combatTickMasked, 'FullRunMode')).Count
    $tickResponseReads = ([regex]::Matches($combatTickMasked, 'CombatResponseMode')).Count
    Assert-Input ($tickModeReads -eq 14) "CombatTick FullRunMode reads=$tickModeReads expected 14"
    Assert-Input ($tickResponseReads -eq 0) "CombatTick must not read CombatResponseMode (reads=$tickResponseReads)"
    $calleeCounts = [ordered]@{}
    foreach ($callee in @(
        @{ name = 'CombatTargetGoal'; signature = 'private Vector2 CombatTargetGoal('; expected = 2 },
        @{ name = 'CombatMoveTo'; signature = 'private void CombatMoveTo('; expected = 5 },
        @{ name = 'CombatSelectTarget'; signature = 'private AIActor CombatSelectTarget('; expected = 1 },
        @{ name = 'CombatVoteTarget'; signature = 'private AIActor CombatVoteTarget('; expected = 1 }
    )) {
        $body = Get-MethodBody $combatText $callee.signature
        Assert-Input ($null -ne $body) "$($callee.name) body missing"
        $reads = ([regex]::Matches((Get-MaskedCode $body), 'FullRunMode')).Count
        Assert-Input ($reads -eq $callee.expected) "$($callee.name) FullRunMode reads=$reads expected $($callee.expected)"
        $calleeCounts[$callee.name] = $reads
    }
    # Switch read counts are asserted on the raw text (S1/S2): masking hides the literal switch names.

    $staticInventory = [ordered]@{
        observerDispatch = 3
        playerControllerUpdatePrefix = 1
        combatTickModeReads = $tickModeReads
        combatLoopDirectModeReads = 2
        combatLoopResponseReads = 1
        rushVictoryInputCall = 1
        walkLoopModeReads = 1
        callee = $calleeCounts
        basis = 'source-text inventory from masked code; compile-time condition, not a runtime call meter'
        claim = 'inside the listed sites the two flags are bool field reads after the Awake resolution; no claim about unlisted or runtime paths'
    }

    # ---- S6 a1 regression receipt (optional; G1 runs first) ----
    if ($A1ResultPath) {
        $a1Path = [IO.Path]::GetFullPath($A1ResultPath)
        Assert-Input (Test-Path -LiteralPath $a1Path) "a1 result missing: $a1Path"
        $a1 = Get-Content -LiteralPath $a1Path -Raw | ConvertFrom-Json
        Assert-Input ([int]$a1.checks -eq 129) "a1 checks=$($a1.checks) expected 129"
        Assert-Input ([int]$a1.providerCalls -eq 1) "a1 providerCalls=$($a1.providerCalls) expected 1"
        Assert-Input ([bool]$a1.mutantKilled) 'a1 mutantKilled expected true'
        $a1Regression = [ordered]@{
            path = $a1Path
            sha256 = (Get-FileHash -LiteralPath $a1Path -Algorithm SHA256).Hash
            checks = [int]$a1.checks
            providerCalls = [int]$a1.providerCalls
            mutantKilled = [bool]$a1.mutantKilled
            laneConstant = $a1.lane
            srcEpochConstant = $a1.srcEpoch
            provenance = 'b1 worktree sources rerun through the unchanged a1 script; lane=293-a1/srcEpoch=1 are script constants and the nested identity.json is absent, so this is not a1 historical provenance'
        }
    }

    # ---- evidence ----
    $identity = $null
    $identityPath = Join-Path $evidence 'identity.json'
    if (Test-Path -LiteralPath $identityPath) { $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json }
    $result = [ordered]@{
        passed = $true
        ticket = $ticket
        lane = $laneName
        nativeUnityExecution = $false
        harmonyPatchExecution = $false
        epoch = $epoch
        productHash = $productHash
        wireRevision = $wireRevision
        checks = $script:gateChecks + $harnessChecks
        gateChecks = $script:gateChecks
        harnessChecks = $harnessChecks
        providerCalls = [ordered]@{ mode = 1; response = 1 }
        providerCallsTotal = $providerCalls
        mutantKilled = $true
        mutants = $mutantResults
        staticInventory = $staticInventory
        sites = $sites
        navigationExtractionContract = [ordered]@{ script = 'tests/test_fullrun_navigation.ps1:64'; stageFieldMatches = $stageFieldCount; routeNameGetterUnchanged = $true }
        bossRushMutationAnchors = [ordered]@{ script = 'tests/test_bossrush_probe.ps1:108/:110/:159'; fullRunBossRushGetterUnchanged = $true; skipPaymentArgUnchanged = $true }
        a1Regression = $a1Regression
        argBlockSha256 = (Get-StringSha256 $argText)
        argBlockBytes = [Text.Encoding]::UTF8.GetByteCount($argText)
        inputs = $manifest
        identity = $(if ($identity) { [ordered]@{ lane = $identity.lane; ticket = $identity.ticket; epoch = $identity.epoch; wireRevision = $identity.wireRevision; deployedArtifact = $identity.deployedArtifact } } else { $null })
        evidenceRoot = $evidence
        output = $out
        uncovered = @(
            [ordered]@{ item = 'static-inventory'; reasonCode = 'NO_RUNTIME_CALL_METER'; detail = 'reads are zero only inside the S5 listed sites; exhaustiveness over every runtime path is not instrumented, so this is a static source inventory, not a measured per-frame call count' },
            [ordered]@{ item = 'residual-other-flags'; reasonCode = 'OUT_OF_SCOPE_ARG_BACKED'; detail = 'CombatMode/FloorProgressionMode/NativeCombatMode stay Arg-backed getters; they are read at startup or non-per-frame paths (sites.md 2/3) and b1 does not cache them' },
            [ordered]@{ item = 'residual-fullrun-route'; reasonCode = 'EXTRACTION_CONSTRAINT'; detail = 'FullRunRouteName getter still reads Arg("-etgm-real-route") per frame on FullRun launches (test_fullrun_navigation.ps1:64 extracts it verbatim)' },
            [ordered]@{ item = 'native call count / CPU / allocation'; reasonCode = 'NO_NATIVE_SLOT'; detail = 'offline provider counts control flow only; no native sampler, no allocation meter, no frame-time claim' },
            [ordered]@{ item = 'frame-time / player stutter effect'; reasonCode = 'WINDOW_NOT_MEASURED'; detail = 'not claimable by this offline gate' },
            [ordered]@{ item = 'startup Arg calls not sampled'; reasonCode = 'NO_NATIVE_SLOT'; detail = 'Awake parse count is asserted statically, not sampled at runtime' },
            [ordered]@{ item = 'other fixtures argv rebuild'; reasonCode = 'OUT_OF_SCOPE'; detail = 'tests/*.cs argv sites outside the FullRun observers/tick are unchanged (sites.md 4)' },
            [ordered]@{ item = 'co-op PlayerController count N'; reasonCode = 'UNVERIFIED'; detail = 'the PlayerController.Update prefix is one guard per instance; N instances per frame is not measured' }
        )
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8NoBOM
    Write-Output "FULLRUN-MODE-CACHE PASS $out"
} catch {
    $message = $_.Exception.Message
    $class = if ($message -match '^(FAIL_INPUT_CONTRACT|FAIL_FIXTURE|OFFLINE_FAIL)') { $Matches[1] } else { 'OFFLINE_FAIL' }
    $failure = [ordered]@{
        passed = $false
        failureClass = $class
        failure = $message
        ticket = $ticket
        lane = $laneName
        nativeUnityExecution = $false
        epoch = $epoch
        productHash = $productHash
        wireRevision = $wireRevision
        gateChecks = $script:gateChecks
        harnessChecks = $harnessChecks
        inputs = $manifest
        evidenceRoot = $evidence
        output = $out
    }
    $failure | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "FAIL $message"
    throw
}
