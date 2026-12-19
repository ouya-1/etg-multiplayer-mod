#requires -Version 7
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$file = 'EtgMultiplayerBosses.cs'
$before = git -C $root show "f40ad2ec:src/$file"
if ($LASTEXITCODE) { throw 'Missing f40ad2ec Boss source' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$code = @'
using System;
using System.Collections.Generic;
using UnityEngine;
using EtgMultiplayer;
namespace UnityEngine {
    struct Vector2 { public Vector2(float x, float y) {} }
    struct Vector3 { public Vector3(float x, float y, float z) {} }
    struct IntVector2 { public IntVector2(int x, int y) {} }
    struct Color { public Color(float r, float g, float b, float a) {} }
    static class Time { public static float unscaledTime = 1f; }
    static class Mathf { public static float Abs(float v) { return Math.Abs(v); } }
}
class Compare {
    public static void Main() {
        string a = new Before().Trace(), b = new After().Trace();
        if (a != b) throw new Exception(a + " != " + b);
        foreach (int n in new int[] { 0, 1, 3 }) {
            long oldBytes = new Before().Measure(n), newBytes = new After().Measure(n);
            Console.WriteLine("4096 packets, records={0} allocated={1} -> {2} B", n, oldBytes, newBytes);
            if (newBytes >= oldBytes) throw new Exception("No allocation reduction");
        }
    }
}
'@
$fixture = @'
    class EnemyState { public string guid; }
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    const string GullEnemyGuid = "gull";
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    bool failLog;
    void LogBoth(string message) { if (failLog) throw new ApplicationException(); }
    static byte[] Packet(int count, uint seq) {
        byte[] p = new byte[12 + count * BossRecordSize];
        p[5] = 31; p[6] = (byte)count;
        Array.Copy(BitConverter.GetBytes(seq), 0, p, 8, 4);
        for (int i = 0; i < count; i++) {
            int pos = 12 + i * BossRecordSize;
            p[pos] = (byte)(i + 1);
            foreach (int offset in new int[] { 8, 12, 80, 84 })
                Array.Copy(BitConverter.GetBytes(1f), 0, p, pos + offset, 4);
        }
        return p;
    }
    string State() {
        string s = bossSequence + ":" + bossRxAccepted + ":" + bossRxStale + ":" + bossRxInvalid
            + ":" + bossRxIntroInvalid + ":" + bossHostBlankLimited;
        foreach (BossFrame f in bossFrames.Values) s += "/" + f.id + "=" + f.health;
        return s + ";";
    }
    public string Trace() {
        HandleBossState(Packet(3, 1));
        string trace = State();
        HandleBossState(Packet(0, 1));
        trace += State();
        byte[] p = Packet(2, 2);
        p[12 + BossRecordSize] = 1;
        failLog = true;
        try { HandleBossState(p); throw new Exception("Duplicate accepted"); }
        catch (ApplicationException) { failLog = false; }
        trace += State();
        p[12 + BossRecordSize] = 2;
        p[12 + BossRecordSize + 40] = 1;
        HandleBossState(p);
        trace += State();
        Array.Copy(BitConverter.GetBytes(float.NaN), 0, p, 12 + BossRecordSize + 8, 4);
        HandleBossState(p);
        trace += State();
        if (bossFrames.Count != 3 || bossSequence != 1) throw new Exception("Partial publication");
        HandleBossState(Packet(1, 2));
        trace += State();
        if (bossFrames.Count != 1 || !bossFrames.ContainsKey(1)) throw new Exception("Dirty scratch");
        HandleBossState(Packet(0, 3));
        if (bossFrames.Count != 0 || bossSequence != 3) throw new Exception("Empty clear");
        return trace + State();
    }
    public long Measure(int n) {
        byte[] p = Packet(n, 1);
        for (int i = 1; i <= 128; i++) { p[8] = (byte)i; HandleBossState(p); }
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 129; i <= 4224; i++) {
            p[8] = (byte)i; p[9] = (byte)(i >> 8);
            HandleBossState(p);
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (bossRxAccepted != 4224 || bossFrames.Count != n) throw new Exception("Measurement skipped");
        return bytes;
    }
}
'@
foreach ($variant in 'Before','After') {
    $source = if ($variant -eq 'Before') { $before -join "`n" } else { [IO.File]::ReadAllText((Resolve-EtgmSrc $root $file)) }
    # Project only the selected receiver fields onto the fixture's flat layout.
    if ($variant -eq 'After') {
        $source = $source.Replace('bossesState.', '')
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    $names = @('BossRecordSize','BossPacketFlagHostManualCamera','BossPacketFlagHostLockToRoom',
        'BossPacketFlagHostPitTilesBlocked','BossPacketFlagHostSpotlight','BossPacketFlagHostBlankLimited',
        'bossStateFloatScratch','bossStateFiniteOffsets','bossFrames','BossFrame','bossSequence','bossReceivedAt',
        'bossHostManualCamera','bossHostLockToRoom','bossHostPitTilesBlocked','bossHostSpotlight','bossHostBlankLimited',
        'bossRxAccepted','bossRxInvalidLogged','bossRxIntroInvalid','bossRxIntroInvalidLogged','bossIntroFlagsSeen',
        'HandleBossState','BossIntroFieldsValid','RecordBossIntroFlags')
    if ($variant -eq 'After') {
        $names += 'incomingBossFrames'
        $code += [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerActorPacketWire.cs'))
    }
    $code += "`nclass $variant {`n"
    foreach ($name in $names) {
        $pool = $plugin.Members
        if ($variant -eq 'After' -and $name -in 'bossHostLockToRoom','bossHostPitTilesBlocked','bossRxInvalidLogged','bossRxIntroInvalid','bossRxIntroInvalidLogged') {
            $pool = ($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'BossesState' }).Members
        }
        $member = @($pool | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($member.Count -ne 1) { throw "Missing or ambiguous $name" }
        $code += $member[0].ToString() + "`n"
    }
    $code += $fixture
}
$outRoot = if ($env:ETGM_TEST_TEMP_OUTPUT -eq '1') { $env:TEMP } else { Join-Path $root 'build' }
$out = New-Item -ItemType Directory -Path (Join-Path $outRoot ('boss-rx-2310-' + [guid]::NewGuid()))
$cs = Join-Path $out.FullName 'Compare.cs'
$exe = Join-Path $out.FullName 'Compare.exe'
[IO.File]::WriteAllText($cs, $code, [Text.UTF8Encoding]::new($true))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /optimize+ /langversion:5 /nowarn:0649,0414,0169 "/out:$exe" $cs
if ($LASTEXITCODE) { throw 'Compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Comparison failed' }
