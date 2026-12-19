# Offline, isolated numeric write sites only. No Unity, packet builders or strings.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$pattern = 'Array\.Copy\(BitConverter\.GetBytes\(([^)]+)\), (?:0, (\w+), ([^,]+)|(\w+)), 4\);'
foreach ($p in 'FoyerLobby','BossAssembly','Floors') {
    $file = "src/EtgMultiplayer$p.cs"
    $old = (git -C $root show "9511495d:$file") -join "`n"
    if ($LASTEXITCODE) { throw "git show $file" }
    $now = (Get-Content -LiteralPath (Resolve-EtgmSrc $file) -Encoding utf8) -join "`n"
    $helper = [regex]::Match($now, "(?s)        \[System.Runtime.InteropServices.StructLayout.*?private static void Copy${p}Wire\(.*?\n        }\n\n").Value
    if (!$helper -or $now.Contains('BitConverter.GetBytes(')) { throw $file }
    $body = $now.Replace($helper,'')
    $expected = [regex]::Replace($old,$pattern,{
        param($m)
        $g = $m.Groups
        if ($g[4].Success) { "Write${p}Wire($($g[4]), 0, $($g[1]));" }
        else { "Write${p}Wire($($g[2]), $($g[3]), $($g[1]));" }
    })
    if ($body -cne $expected) { Write-Warning "$file layout differs from 9511495d; checking exact ordered write expressions and runtime bytes instead." }

    # One case per source statement, so later packet writes cannot hide mismatches.
    function Cases($lines) {
        $k = 0
        foreach ($line in $lines) {
            "case $k : $($line.Value) break;"
            $k++
        }
    }
    $before = [regex]::Matches($old,$pattern)
    $after = @([regex]::Matches($body,"Write${p}Wire\([^;]+;"))
    # These later protocol fields are not part of the frozen numeric-site cohort.
    $newSites = switch ($p) {
        FoyerLobby { 'WriteFoyerLobbyWire(state, 180, lobbyConfigRevision);'; 'WriteFoyerLobbyWire(packet, 16, lobbyConfigRevision);' }
        Floors { 'WriteFloorsWire(bytes, 0, sessionEpoch);'; 'WriteFloorsWire(ready, PacketSize, binding == 0 ? 0u : VisualReadyTag | (own ? 1u : 0u));'; 'WriteFloorsWire(ready, PacketSize + 4, binding);' }
    }
    foreach ($site in $newSites) { if (@($after | Where-Object Value -ceq $site).Count -ne 1) { throw "$file unexpected later wire site $site" } }
    $after = @($after | Where-Object {$_.Value -cnotin $newSites})
    $expectedCalls = @([regex]::Matches($expected,"Write${p}Wire\([^;]+;") | ForEach-Object Value)
    $actualCalls = @($after | ForEach-Object Value)
    if (($expectedCalls -join "`n") -cne ($actualCalls -join "`n")) { throw "$file ordered write expressions or offsets changed" }
    $n = $before.Count
    if ($n -ne $(if ($p -eq 'FoyerLobby') {10} else {9}) -or $after.Count -ne $n) { throw $file }
    $type = Add-Type -PassThru -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
public static class W5$p {
$helper
    struct Point { public float x,y; }
    struct Gate { public Point meeting; public Point[] landing; public int key; public uint token; }
    struct Floor { public int generation,seed,nextIndex; public uint epoch; }
    static Gate gate;
    static Floor floor;
    static uint lobbyEpoch,lobbyRevision,lobbyStartId,lobbyRequestId,Magic,bossAssemblySequence,sessionEpoch;
    static uint[] lobbyAcknowledgedRequests = new uint[4];
    static int i,slot,myFloor;
    static void Init(uint bits,int index) {
        i = slot = index;
        lobbyEpoch = lobbyRevision = lobbyStartId = lobbyRequestId = Magic = sessionEpoch =
            lobbyAcknowledgedRequests[i] = floor.epoch = gate.token = bits;
        myFloor = gate.key = floor.generation = floor.seed = floor.nextIndex = unchecked((int)bits);
        gate.landing = new Point[4];
        float v = BitConverter.Int32BitsToSingle(myFloor);
        gate.meeting = gate.landing[slot] = new Point { x=v,y=v };
    }
    static void Encode(bool current,int k,byte[] packet) {
        byte[] state = packet, ack = packet, ready = packet;
        unchecked {
            if (current) switch (k) {
                $(Cases $after)
            } else switch (k) {
                $(Cases $before)
            }
        }
    }
    static Type Try(bool current,int k,byte[] b,uint bits,out uint end) {
        bossAssemblySequence = bits;
        try { Encode(current,k,b); return null; }
        catch (Exception ex) { return ex.GetType(); }
        finally { end = bossAssemblySequence; }
    }
    static long Measure(bool current,int repeats) {
        byte[] b = new byte[148];
        long first = GC.GetAllocatedBytesForCurrentThread();
        for(int r=0;r<repeats;r++)
            for(int k=0;k<$n;k++) Encode(current,k,b);
        return GC.GetAllocatedBytesForCurrentThread()-first;
    }
    public static string Run() {
        foreach(uint bits in new uint[]{0,1,0xffffffff,0x80000000,0x7fffffff,0x7f800000,0xff800000,
                                        0x7fc01234,0xffc05678,0x7f800001,0xdeadbeef,0x3f800000})
        for(int j=0;j<4;j++) {
            Init(bits,j);
            for(int k=0;k<$n;k++)
            for(int len=0;len<=148;len++) {
                byte[] a = new byte[len], b = new byte[len];
                for(int t=0;t<len;t++) a[t]=b[t]=0xa5;
                uint u,w;
                Type baseline = Try(false,k,a,bits,out u);
                Type actual = Try(true,k,b,bits,out w);
                if(baseline!=actual || u!=w || (len==148 && actual!=null)) throw new Exception("bounds/sequence "+k);
                if(len==148) {
                    byte[] other = new byte[len];
                    Encode(true,k,other);
                    Array.Clear(other,0,len);
                }
                for(int t=0;t<len;t++) if(a[t]!=b[t]) throw new Exception("byte mismatch "+k);
            }
        }
        Measure(false,2000); Measure(true,2000);
        long oldBytes = Measure(false,10000), newBytes = Measure(true,10000);
        if(oldBytes<=0 || newBytes!=0) throw new Exception("allocation "+oldBytes+" -> "+newBytes);
        return "$p $n sites x 10000 PASS: "+oldBytes+" -> "+newBytes+" B";
    }
}
"@ | Where-Object Name -eq "W5$p"
    $type::Run()
}
