param(
    # Evidence root; default is this repository's build/lane-293-a1. This lane passes the main-tree
    # ...\multiplayer_mod\build\lane-293-a1 so the offline evidence stays there (D4 execution rule).
    [string]$EvidenceRoot = ''
)

# Offline equivalence regression for #293: RealPlayProbe.Arg caches the process command line once.
# It extracts the real Arg block from tests/RealPlayProbe.cs, injects a counting provider, and checks
# the pre-existing first-name/next-token semantics plus the cache control flow. It never launches the
# game, never loads the plugin and never writes tests/ or src/.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$repo = Split-Path -Parent $PSScriptRoot
if (-not $EvidenceRoot) { $EvidenceRoot = Join-Path $repo 'build/lane-293-a1' }
$evidence = [IO.Path]::GetFullPath($EvidenceRoot).TrimEnd([char[]]@([char]'\', [char]'/'))
$suffix = [IO.Path]::Combine('build', 'lane-293-a1')
if (-not $evidence.EndsWith($suffix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "EvidenceRoot must end with '$suffix': $evidence"
}
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$nonce = [guid]::NewGuid().ToString('N').Substring(0, 8)
$out = [IO.Path]::GetFullPath((Join-Path $evidence ("arg-cache-$stamp-$nonce")))
if (-not $out.StartsWith($evidence + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output is not a child of EvidenceRoot: $out"
}
if (Test-Path -LiteralPath $out) { throw "Output already exists: $out" }
$null = New-Item -ItemType Directory -Path $out
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs

$manifest = foreach ($item in @(
    @{ name = 'RealPlayProbe.cs'; path = (Join-Path $PSScriptRoot 'RealPlayProbe.cs') },
    @{ name = 'test_realplay_probe_arg_cache.ps1'; path = $PSCommandPath },
    @{ name = 'run_real_play_probe.ps1'; path = (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') }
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

$probePath = Join-Path $inputs 'RealPlayProbe.cs'
$probeText = [IO.File]::ReadAllText($probePath)
$probeHash = ($manifest | Where-Object { $_.name -eq 'RealPlayProbe.cs' }).sha256
$probeBytes = (Get-Item -LiteralPath $probePath).Length

function Get-MaskedCode([string]$text) {
    # Minimal C# lexer: comments and string/char literals become spaces, code and newlines stay.
    # Masking (not deleting) keeps every index aligned with the raw source for the S2 position check.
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

function New-HarnessSource([string]$argBlock) {
    $header = @'
using System;

public sealed partial class RealPlayProbe
{
'@
    $helpers = @'
    public string ArgForTest(string name) { return Arg(name); }
    public static void ResetCacheForTest() { commandLineArgs = null; }
'@
    $footer = @'
}

public static class TestArgs
{
    public static string[] Args;
    public static int Calls;
    public static string[] Read() { Calls++; return Args; }
    public static void Reset(string[] args) { Args = args; Calls = 0; }
}

public static class Program
{
    static int checks;
    static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++;
    }
    static string OldArg(string[] args, string name)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
    public static int Main()
    {
        try
        {
            RealPlayProbe a = new RealPlayProbe();
            RealPlayProbe b = new RealPlayProbe();

            TestArgs.Reset(new string[] { "prog", "-etgm-tag", "A" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-tag") == "A", "C1 value");
            Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");
            Check(a.ArgForTest("-etgm-missing") == null, "C2 missing null");
            Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");

            TestArgs.Reset(new string[] { "prog", "-etgm-x", "first", "-etgm-x", "second" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-x") == "first", "C3 duplicate first");
            Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");

            TestArgs.Reset(new string[] { "prog", "-etgm-x" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-x") == null, "C4 trailing name null");

            TestArgs.Reset(new string[] { "prog", "-etgm-a", "-etgm-b", "v" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-b") == "v", "C5 token as other value");

            TestArgs.Reset(new string[] { "prog", "-etgm-x", "" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-x") == "", "C6 empty string value");
            Check(a.ArgForTest("-etgm-x") != null, "C6 empty string is not null");

            TestArgs.Reset(new string[] { "prog", "-etgm-tag", "A" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-ETGM-TAG") == null, "C7 case sensitive");

            TestArgs.Reset(new string[] { "prog", "-etgm-x", "first", "-etgm-x", "second" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-x") == "first", "C8 read 1");
            Check(a.ArgForTest("-etgm-x") == "first", "C8 read 2");
            Check(a.ArgForTest("-etgm-x") == "first", "C8 read 3");
            Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");

            TestArgs.Reset(new string[] { "prog", "-etgm-a", "1", "-etgm-b", "2" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-a") == "1", "C9 instance a");
            Check(b.ArgForTest("-etgm-b") == "2", "C9 instance b shared cache");
            Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");

            TestArgs.Reset(new string[] { "prog", "-etgm-tag", "A" });
            RealPlayProbe.ResetCacheForTest();
            Check(a.ArgForTest("-etgm-none") == null, "C10 missing first");
            Check(a.ArgForTest("-etgm-tag") == "A", "C10 later existing");
            Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");

            string[][] argvs = new string[][] {
                new string[] { "prog" },
                new string[] { "prog", "-etgm-tag", "A" },
                new string[] { "prog", "-etgm-x", "first", "-etgm-x", "second" },
                new string[] { "prog", "-etgm-a", "-etgm-b", "v" },
                new string[] { "prog", "-etgm-x", "" },
                new string[] { "prog", "-ETGM-TAG" },
                new string[] { "prog", "-x", "1", "-y" },
                new string[] { "prog", "--", "-a", "v" },
                new string[] { "prog", "-x", "", "-x", "z" }
            };
            string[] names = new string[] { "-etgm-tag", "-ETGM-TAG", "-etgm-x", "-etgm-a", "-etgm-b", "-etgm-none", "-x", "-y", "--", "", null };
            foreach (string[] argv in argvs)
            {
                TestArgs.Reset(argv);
                RealPlayProbe.ResetCacheForTest();
                foreach (string name in names)
                {
                    string expected = OldArg(argv, name);
                    string actual = a.ArgForTest(name);
                    Check(actual == expected, "oracle name=" + (name == null ? "<null>" : name) + " argvLen=" + argv.Length);
                }
                Check(TestArgs.Calls == 1, "provider calls=" + TestArgs.Calls + " expected 1");
            }

            Console.WriteLine("PASS " + checks + " checks; providerCalls=" + TestArgs.Calls);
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
    return $header + $fieldText + [char]10 + $argBlock + [char]10 + $helpers + [char]10 + $footer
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
$rawCalls = $null
$codeCalls = $null

try {
    if (-not (Test-Path -LiteralPath $csc)) { throw "FAIL_FIXTURE csc missing: $csc" }

    # ---- S: extraction contract ----
    $fieldMatches = [regex]::Matches($probeText, '(?m)^    private static string\[\] commandLineArgs;\r?$')
    if ($fieldMatches.Count -ne 1) { throw "FAIL_INPUT_CONTRACT cache field matches=$($fieldMatches.Count) expected 1" }
    $fieldText = $fieldMatches[0].Value
    $signature = '    private string Arg(string name)'
    $argAt = $probeText.IndexOf($signature, [StringComparison]::Ordinal)
    if ($argAt -lt 0) { throw 'FAIL_INPUT_CONTRACT Arg signature missing' }
    if ($probeText.IndexOf($signature, $argAt + 1, [StringComparison]::Ordinal) -ge 0) { throw 'FAIL_INPUT_CONTRACT duplicate Arg signature' }
    if ($fieldMatches[0].Index -gt $argAt) { throw 'FAIL_INPUT_CONTRACT cache field must precede Arg' }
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
    if ($argEnd -lt 0) { throw 'FAIL_INPUT_CONTRACT unclosed Arg block' }
    $argText = $probeText.Substring($argAt, $argEnd - $argAt + 1)

    if ($argText -notmatch 'Array\.IndexOf\(args, name\)') { throw 'FAIL_INPUT_CONTRACT Arg lost Array.IndexOf(args, name)' }
    if ($argText -notmatch 'at \+ 1 < args\.Length') { throw 'FAIL_INPUT_CONTRACT Arg lost end guard' }
    if (([regex]::Matches($argText, 'commandLineArgs')).Count -ne 2) { throw 'FAIL_INPUT_CONTRACT Arg cache references expected 2' }
    if (([regex]::Matches($argText, 'commandLineArgs\s*=')).Count -ne 1) { throw 'FAIL_INPUT_CONTRACT single cache assignment expected' }
    if (([regex]::Matches($argText, '=\s*commandLineArgs\b')).Count -ne 1) { throw 'FAIL_INPUT_CONTRACT single cache read expected' }

    # ---- S1/S2: code-only command-line API count ----
    $masked = Get-MaskedCode $probeText
    $callPattern = 'Environment\s*\.\s*GetCommandLineArgs\s*\(\s*\)'
    $rawCalls = [regex]::Matches($probeText, $callPattern).Count
    $codeCalls = [regex]::Matches($masked, $callPattern)
    if ($codeCalls.Count -ne 1) { throw "FAIL_INPUT_CONTRACT code GetCommandLineArgs count=$($codeCalls.Count) expected 1" }
    if ($codeCalls[0].Index -lt $argAt -or $codeCalls[0].Index -gt $argEnd) { throw 'FAIL_INPUT_CONTRACT GetCommandLineArgs outside Arg' }

    # ---- harness: real Arg block with a counting provider ----
    if (([regex]::Matches($argText, [regex]::Escape('Environment.GetCommandLineArgs()'))).Count -ne 1) {
        throw 'FAIL_INPUT_CONTRACT Arg must contain exactly one Environment.GetCommandLineArgs()'
    }
    $argCode = $argText.Replace('Environment.GetCommandLineArgs()', 'TestArgs.Read()')
    $mutantArg = [regex]::Replace($argCode,
        'string\[\]\s+args\s*=\s*commandLineArgs;\s*\r?\n\s*if\s*\(args\s*==\s*null\)\s*commandLineArgs\s*=\s*args\s*=\s*TestArgs\.Read\(\);',
        'string[] args = TestArgs.Read();')
    if ($mutantArg -eq $argCode) { throw 'FAIL_FIXTURE mutant cache-guard substitution did not apply' }

    $normalExe = Invoke-Compile 'arg-cache-current' (New-HarnessSource $argCode)
    $normal = Invoke-Harness 'arg-cache-current' $normalExe
    $normalText = (@($normal.lines) | ForEach-Object { [string]$_ }) -join [char]10
    if ($normal.code -ne 0) { throw "OFFLINE_FAIL current harness exit=$($normal.code): $normalText" }
    $pass = [regex]::Match($normalText, 'PASS (\d+) checks; providerCalls=(\d+)')
    if (-not $pass.Success) { throw "OFFLINE_FAIL missing PASS line: $normalText" }
    $checks = [int]$pass.Groups[1].Value
    $providerCalls = [int]$pass.Groups[2].Value
    if ($providerCalls -ne 1) { throw "OFFLINE_FAIL providerCalls=$providerCalls expected 1" }

    $mutantExe = Invoke-Compile 'arg-cache-mutant' (New-HarnessSource $mutantArg)
    $mutant = Invoke-Harness 'arg-cache-mutant' $mutantExe
    $mutantText = (@($mutant.lines) | ForEach-Object { [string]$_ }) -join [char]10
    if ($mutant.code -eq 0) { throw 'FAIL_FIXTURE mutant escaped: provider calls==1 assertion did not fail' }
    if ($mutantText -notmatch 'FAIL provider calls=\d+ expected 1') { throw "FAIL_FIXTURE mutant failed unexpectedly: $mutantText" }

    # ---- evidence ----
    $identity = $null
    $identityPath = Join-Path $evidence 'identity.json'
    if (Test-Path -LiteralPath $identityPath) { $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json }
    $result = [ordered]@{
        passed = $true
        ticket = 293
        lane = '293-a1'
        nativeUnityExecution = $false
        checks = $checks
        mutantKilled = $true
        providerCalls = $providerCalls
        rawGetCommandLineArgsCount = $rawCalls
        strippedGetCommandLineArgsCount = $codeCalls.Count
        argMethodSha256 = (Get-StringSha256 $argText)
        probeSourceAtBase = [ordered]@{
            path = 'tests/RealPlayProbe.cs'
            sha256 = $probeHash
            bytes = $probeBytes
            identitySha256 = $(if ($identity) { $identity.probeSourceAtBase.sha256 } else { $null })
            identityBytes = $(if ($identity) { $identity.probeSourceAtBase.bytes } else { $null })
            provenanceOnly = $true
        }
        srcEpoch = 1
        identity = $(if ($identity) { [ordered]@{
            lane = $identity.lane; ticket = $identity.ticket; sourceCommit = $identity.sourceCommit
            worktree = $identity.worktree; worktreeBranch = $identity.worktreeBranch
            baseCommit = $identity.baseCommit; deployedDll = $identity.deployedDll
            evidenceRoot = $identity.evidenceRoot } } else { $null })
        inputs = $manifest
        evidenceRoot = $evidence
        output = $out
        uncovered = @(
            [ordered]@{ item = 'real Unity Mono Environment.GetCommandLineArgs allocation bytes/time'; reasonCode = 'NO_NATIVE_SLOT'; detail = 'offline provider counts control flow only; native sampler weight is recorded by prometheus' },
            [ordered]@{ item = 'frame-time / player stutter effect'; reasonCode = 'WINDOW_NOT_MEASURED'; detail = 'not claimable by this offline gate' },
            [ordered]@{ item = 'other probe classes own argv rebuild'; reasonCode = 'NO_COMPARABLE_BASELINE'; detail = 'out-of-scope per metis plan 2.5' }
        )
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8NoBOM
    Write-Output "REALPLAY-ARG-CACHE PASS $out"
} catch {
    $message = $_.Exception.Message
    $class = if ($message -match '^(FAIL_INPUT_CONTRACT|FAIL_FIXTURE|OFFLINE_FAIL)') { $Matches[1] } else { 'OFFLINE_FAIL' }
    $failure = [ordered]@{
        passed = $false
        failureClass = $class
        failure = $message
        ticket = 293
        lane = '293-a1'
        nativeUnityExecution = $false
        rawGetCommandLineArgsCount = $(if ($null -ne $rawCalls) { $rawCalls } else { $null })
        strippedGetCommandLineArgsCount = $(if ($null -ne $codeCalls) { $codeCalls.Count } else { $null })
        inputs = $manifest
        evidenceRoot = $evidence
        output = $out
    }
    $failure | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "FAIL $message"
    throw
}
