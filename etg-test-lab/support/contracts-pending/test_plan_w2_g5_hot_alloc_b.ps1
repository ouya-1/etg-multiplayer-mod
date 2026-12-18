$ErrorActionPreference='Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$a=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnvironment.cs')
$b=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerStatueTrail.cs')
# Keep the original packet-only fingerprint. Applied receipts now add three
# scalar writes, so also pin the combined order, receipt headers and named offsets.
$wire=(@($a -split "\r?\n"|%{$_.Trim()}|?{$_ -match '^(ProjectileWire\.Write\w+\(packet,|packet\[\d+\] = |byte\[\] packet = new byte)'}) -join "`n")
$digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($wire)))
if($digest -ne '5C8653B8F1E1EBC0E494B160B1697BC1C0978603F5E64D07CB25763B119CEE9B'){throw 'packet writes changed'}
$all=(@($a -split "\r?\n"|%{$_.Trim()}|?{$_ -match '^(ProjectileWire\.Write|(?:packet|receipt)\[\w+\] = |byte\[\] (?:packet|receipt) = new byte)'}) -join "`n")
$combined=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($all)))
if($combined -ne '3660F7A8AF468EE26B1013DC07E3B3C58382D52B41B560806EDA7D003E61B4DD'){throw 'packet/receipt writes changed'}
if(!$a.Contains('WriteUInt16(packet, 44, birth.flags)') -or !$a.Contains('WriteUInt32(packet, 21, unchecked((uint)resolvedId))')){throw 'offsets'}
foreach($token in 'used.Clear();','foreach (uint key in view.trails.Keys)','statueTrailPendingIds.AddRange(statueTrailPending.Keys);','trails[i] = new StatueTrailWire.TrailNode','Trails = trails,'){
 if(!$b.Contains($token)){throw $token}
}
if(!$a.Contains('answered.Clear();')){throw 'scratch reset'}
# Offline collection microbenchmark. uint stands in for node identity, not Unity rendering.
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
public static class G5Alloc {
 static readonly HashSet<uint> used = new HashSet<uint>();
 static readonly List<uint> answered = new List<uint>();
 static readonly List<ushort> pending = new List<ushort>();
 static readonly Dictionary<uint,bool> views = new Dictionary<uint,bool>();
 static readonly Dictionary<ushort,bool> requests = new Dictionary<ushort,bool>();
 static G5Alloc(){for(ushort i=0;i<16;i++){views.Add(i,true);requests.Add(i,true);}}
 static int Frame(bool reuse,int n){
    var ids = reuse ? used : new HashSet<uint>();
    var hits = reuse ? answered : new List<uint>();
    var keys = reuse ? pending : new List<ushort>(requests.Keys);
    ids.Clear();hits.Clear();
    if(reuse){keys.Clear();keys.AddRange(requests.Keys);}
    var nodes = reuse ? null : new List<uint>();
    uint[] frame = reuse ? new uint[n] : null;
    foreach(ushort k in keys){
       if(k>=n)continue;
       ids.Add(k);
       if(k%2==0)hits.Add(k);
       if(reuse)frame[k]=k;else nodes.Add(k);
    }
    if(!reuse)frame=nodes.ToArray();
    int sum=0;
    foreach(uint k in frame)sum=unchecked(sum*31+(int)k);
    foreach(uint k in hits)sum=unchecked(sum*37+(int)k);
    if(reuse){foreach(uint k in views.Keys)if(!ids.Contains(k))sum^=1<<(int)k;}
    else {foreach(uint k in new List<uint>(views.Keys))if(!ids.Contains(k))sum^=1<<(int)k;}
    return sum;
 }
 public static long Measure(bool reuse){
    for(int i=16;i>=0;i--)if(Frame(false,i)!=Frame(true,i))throw new Exception("frame mismatch");
    long start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<10000;i++)Frame(reuse,16);
    return GC.GetAllocatedBytesForCurrentThread()-start;
 }
}
"@
$before=[G5Alloc]::Measure($false)
$after=[G5Alloc]::Measure($true)
if($after -ge $before){throw 'no reduction'}
"PASS 5/5 (wire fingerprint, offsets, source guards, 17 frame sizes, allocation reduction); 10000 modeled frames: $before -> $after bytes"
