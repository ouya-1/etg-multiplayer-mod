#requires -Version 7.0
# C4: no Unity assemblies or shared build directory. Run with pwsh -NoProfile.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
. (Join-Path $root 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $src) { $byLeaf.Add($item.Name, $item.FullName) }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Read-Class([string]$file, [string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "$file parse errors: $($errors -join '; ')" }
    $unit = $tree.GetRoot()
    if ($unit.Members.Count -ne 1 -or $unit.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or
        $unit.Members[0].Members.Count -ne 1 -or $unit.Members[0].Members[0].Kind() -ne 'ClassDeclaration') {
        throw "Unexpected compilation unit: $file"
    }
    return $unit.Members[0].Members[0]
}

# Only the frozen C0 input uses the plan's line anchors. Match complete syntax
# nodes in the current files, not slices of text or just a set of method names.
function Get-OriginalPart($member) {
    if ($member.Kind() -eq 'FieldDeclaration') { return 'Fields' }
    $line = $member.GetLocation().GetLineSpan().StartLinePosition.Line + 1
    if ($line -lt 334)  { return 'Root' }
    if ($line -lt 866)  { return 'DefinitionsSync' }
    if ($line -lt 1501) { return 'CaptureHooks' }
    if ($line -lt 1630) { return 'LiveJournal' }
    if ($line -lt 2439) { return 'CaptureHooks' }
    if ($line -lt 2655) { return 'LiveJournal' }
    if ($line -lt 3607) { return 'ReplayApply' }
    if ($line -lt 4286) { return 'Root' }
    return 'Recovery'
}

$pin = '68f9f7f9:src/EtgMultiplayerGoop.cs'
$before = git --no-optional-locks -C $root show $pin
if ($LASTEXITCODE) { throw "C4 requires the baseline source at $pin" }
$original = Read-Class $pin ($before -join [char]10)
$parts = 'Root', 'DefinitionsSync', 'CaptureHooks', 'LiveJournal', 'ReplayApply', 'Recovery'
$pending = @{}
foreach ($name in $parts + 'Fields') { $pending[$name] = [Collections.Generic.Queue[object]]::new() }
foreach ($member in $original.Members) { $pending[(Get-OriginalPart $member)].Enqueue($member) }
$fields = $pending.Fields.Count
$prior = @{}
$current = @{}
foreach ($name in $parts + 'ReplayTimingRules') {
    $suffix = if ($name -eq 'Root') { '' } else { $name }
    $path = $byLeaf.get_Item("EtgMultiplayerGoop$suffix.cs")
    $lines = [IO.File]::ReadAllLines($path)
    $limit = if ($name -eq 'Root') { 1200 } else { 1800 }
    if ($lines.Length -gt $limit) { throw "$name exceeds $limit lines" }
    $type = Read-Class $path ($lines -join [char]10)
    Write-Host "$name $($lines.Length)/$limit lines"
    if ($name -eq 'ReplayTimingRules') {
        if ($type.Identifier.ValueText -cne 'GoopReplayTimingRules' -or
            $type.Modifiers.ToString() -cne 'internal static' -or
            $type.ToString() -match '\b(BraveTime|UnityEngine|EtgMultiplayerPlugin)\b') {
            throw 'Expected standalone GoopReplayTimingRules'
        }
        $rules = $path
        continue
    }
    if ($type.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $type.Modifiers.ToString() -cne 'public partial') {
        throw "Wrong partial class in $path"
    }
    foreach ($node in $type.Members) {
        $group = $name
        if ($node.Kind() -eq 'FieldDeclaration') {
            if ($name -ne 'Root') { throw "Plugin field outside the root in $path" }
            $group = 'Fields'
        }
        if (!$pending[$group].Count) { throw "Extra member in $path at $($node.GetLocation())" }
        $old = $pending[$group].Dequeue()
        # Only the two adapters may change bodies. This also protects the full
        # hook registration, iterator paths and distinct session/floor resets.
        $adapter = $group -ne 'Fields' -and $old.Identifier.ValueText -cin 'GoopTickClock', 'RemainingTicks'
        if (![Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($old, $node, $adapter)) {
            throw "$group differs at $($node.GetLocation()) (baseline $($old.GetLocation()))"
        }
        if ($adapter) {
            $prior[$old.Identifier.ValueText] = $old.ToString()
            $current[$node.Identifier.ValueText] = $node.ToString()
        }
    }
}
foreach ($group in $pending.Keys) {
    if ($pending[$group].Count) { throw "Missing $($pending[$group].Count) members in $group" }
}
if ($current.Count -ne 2) { throw 'Missing clock or remaining-life adapter' }
Write-Host "Roslyn: $($original.Members.Count) members, $fields ordered fields, 2 adapter signatures."

# Exercise the actual private adapters before and after the split. The only
# fake is the source of scaled game time, including a counter for lazy reads.
$probe = @'
    internal sealed class PROBE
    {
        CLOCK
        REMAINDER

        private int checks;
        private void Check<T>(T expected, T actual, string label)
        {
            if (!object.Equals(expected, actual))
                throw new Exception(GetType().Name + " " + label + ": expected " + expected + ", got " + actual);
            checks++;
        }

        internal int Run()
        {
            GoopTickClock clock = new GoopTickClock();
            BraveTime.seconds = 0.25f;
            Check(12u, clock.Now, "round midpoint down to even");
            BraveTime.seconds = 0.75f;
            Check(38u, clock.Now, "round midpoint up to even");
            Check(0f, GoopTickClock.Elapsed(7u, 7u), "paused");
            Check(0f, GoopTickClock.Elapsed(6u, 7u), "future sample");
            Check(0.5f, GoopTickClock.Elapsed(14u, uint.MaxValue - 10u), "elapsed wraps");
            Check(0f, GoopTickClock.Elapsed(0x80000000u, 0u), "half range");

            BraveTime.seconds = 10f;
            clock.Reset();
            Check(0u, clock.Now, "reset origin");
            Check(false, clock.Aligned, "no header");
            BraveTime.seconds = 11f;
            Check(50u, clock.Now, "scaled second");
            Check(50u, clock.Now, "paused poll");
            BraveTime.reads = 0;
            Check(0f, clock.AgeSince(0u), "unaligned baseline");
            Check(0, BraveTime.reads, "no unaligned clock read");

            clock.Observe(uint.MaxValue, uint.MaxValue - 24u);
            Check(true, clock.Aligned, "first header");
            Check(uint.MaxValue - 24u, clock.Now, "align");
            BraveTime.seconds = 12f;
            Check(25u, clock.Now, "host tick wraps");
            Check(1f, clock.AgeSince(uint.MaxValue - 24u), "wrapped age");
            Check(0f, clock.AgeSince(26u), "future host tick");
            BraveTime.reads = 0;
            clock.Observe(uint.MaxValue, 300u);
            clock.Observe(uint.MaxValue - 1u, 400u);
            clock.Observe(0x7fffffffu, 500u);
            Check(0, BraveTime.reads, "duplicate, stale and half-range headers");
            Check(25u, clock.Now, "no rewind");
            clock.Observe(0u, 80u);
            Check(80u, clock.Now, "sequence wraps");
            clock.Observe(uint.MaxValue, 999u);
            Check(80u, clock.Now, "stale pre-wrap header");
            clock.Reset();
            Check(false, clock.Aligned, "floor reset");
            clock.Observe(0u, 33u);
            Check(33u, clock.Now, "same sequence on new floor");

            BraveTime.reads = 0;
            Check(uint.MaxValue, RemainingTicks(0f, float.MaxValue), "eternal");
            Check(0, BraveTime.reads, "no clock for eternal");
            Check(401u, RemainingTicks(10f, 10f), "finite life");
            Check(1, BraveTime.reads, "one sample");
            BraveTime.seconds = 19.5f;
            Check(26u, RemainingTicks(10f, 10f), "exact tick plus one");
            Check(26u, RemainingTicks(10f, 10f), "paused repair");
            BraveTime.seconds = 20f;
            Check(0u, RemainingTicks(10f, 10f), "deadline");
            BraveTime.seconds = 21f;
            Check(0u, RemainingTicks(10f, 10f), "expired replay");
            BraveTime.seconds = 0f;
            Check(1u, RemainingTicks(0f, 0.001f), "subtick");
            Check(2u, RemainingTicks(0f, 0.02f), "single precision multiply");
            Check(2u, RemainingTicks(0f, 0.029f), "fractional tick");
            Check(uint.MaxValue - 1u, RemainingTicks(0f, 1e9f), "finite cap");
            Check(0u, RemainingTicks(0f, float.NaN), "not a number");
            Check(0u, RemainingTicks(0f, float.PositiveInfinity), "infinite");
            Check(0u, RemainingTicks(float.MaxValue, 2e38f), "overflowed deadline");
            return checks;
        }
    }
'@

$fixture = @'
using System;
namespace EtgMultiplayer
{
    internal static class BraveTime
    {
        public static int reads;
        public static float seconds;
        public static float ScaledTimeSinceStartup { get { reads++; return seconds; } }
    }

    BEFORE
    AFTER

    internal static class TimingTest
    {
        public static void Main()
        {
            int baseline = new BeforeSplit().Run();
            int now = new AfterSplit().Run();
            if (baseline != now) throw new Exception("Unequal test counts");
            Console.WriteLine("C4 timing PASS {0}/{0} (same checks passed on baseline)", now);
        }
    }
}
'@
$legacy = $probe.Replace('PROBE', 'BeforeSplit').Replace('CLOCK', $prior.GoopTickClock).Replace('REMAINDER', $prior.RemainingTicks)
$updated = $probe.Replace('PROBE', 'AfterSplit').Replace('CLOCK', $current.GoopTickClock).Replace('REMAINDER', $current.RemainingTicks)
$fixture = $fixture.Replace('BEFORE', $legacy).Replace('AFTER', $updated)

$wire = $byLeaf.get_Item('EtgMultiplayerGoopWire.cs')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$dir = Join-Path (Split-Path -Parent $root) ("etgm-stagec4-goop-$PID-" + [Guid]::NewGuid().ToString('N'))
$test = Join-Path $dir 'Timing.cs'
$exe = Join-Path $dir 'Timing.exe'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $dir
try {
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($test, $fixture, [Text.UTF8Encoding]::new($false))
    & $csc /nologo /langversion:5 /target:exe "/out:$exe" $wire $rules $test
    if ($LASTEXITCODE) { throw "C# 5 compilation failed ($LASTEXITCODE)" }
    & $exe
    if ($LASTEXITCODE) { throw "C4 timing failed ($LASTEXITCODE)" }
}
finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    [IO.File]::Delete($test)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($dir)
}
