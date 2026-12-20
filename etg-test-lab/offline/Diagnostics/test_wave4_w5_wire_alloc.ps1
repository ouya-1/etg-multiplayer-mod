$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
function Fragment($source, $pattern) {
    $m = [regex]::Match($source, $pattern, 'Singleline')
    if (!$m.Success) { throw "Missing encoder: $pattern" }
    $m.Value
}

# Compile actual serialization blocks, replacing Unity send sinks with returns.
function Fixture($version) {
    $src = @{}
    $helpers = ''
    foreach ($name in 'Superhot','MeduziCorpseWire','Spice','RoomLighting') {
        $file = "src/EtgMultiplayer$name.cs"
        if ($version -eq 'Before') {
            $lines = git show "3dee28cc:$file"
            if ($LASTEXITCODE) { throw $file }
            $src[$name] = $lines -join "`n"
        } else {
            $src[$name] = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $file)).Replace("`r",'')
            if ($src[$name].Contains('BitConverter.GetBytes(')) { throw $file }
            $helpers += Fragment $src[$name] ("\[StructLayout\(LayoutKind.Explicit\)\]\s+private struct " + $name + "Native\b.*?\n        }")
        }
    }
    $hot = Fragment $src.Superhot '(?<=hostFloorCounter\)\);).*?BroadcastWorldPacket\(packet\);\s*}'
    $hot = $hot.Replace('SendWorldPacket(packet, manualPeer);','').Replace('BroadcastWorldPacket(packet);','')
    $med = Fragment $src.MeduziCorpseWire 'public const byte Message.*?return packet;\s*}'
    $spice = Fragment $src.Spice 'byte\[\] packet = new byte\[12\];.*?(?=if \(IsClient\) SendWorldPacket)'
    $light = Fragment $src.RoomLighting 'byte\[\] packet = \(byte\[\]\)observation.Packet.Clone\(\);.*?(?=if \(RoomLightingWire.Valid)'
    $marker = Fragment $src.Superhot 'private const byte SuperhotCadenceMarker = [^;]+;'
    $msg = Fragment $src.Spice 'private const byte MsgSpiceState = [^;]+;'
@"
public static class $version {
    $helpers
    $marker
    $msg
    const uint Magic = WireProtocol.Magic;
    $med
    public static byte[] Encode(int path, uint sequence, float value, bool IsClient, byte[] seed) {
        byte ProtocolRevision = (byte)sequence, stage = (byte)(sequence >> 8), mySlot = 5;
        if (path == 0) {
            byte[] packet = (byte[])seed.Clone();
            uint superhotSendSequence = sequence;
            Sample local = new Sample { watchCount = (int)sequence, movementRatio = value };
            float superhotMultiplier = value;
            $hot
            return packet;
        }
        if (path == 1) return Build(ProtocolRevision, (ushort)sequence);
        if (path == 2) {
            $spice
            return packet;
        }
        {
            Sample observation = new Sample { Packet = seed };
            uint roomLightingSequence = sequence;
            $light
            return packet;
        }
    }
}
"@
}

Push-Location (Join-Path $PSScriptRoot '../../..')
try {
    $source = @"
using System;
using System.Runtime.InteropServices;
using SpiceWire = EtgMultiplayer.SpiceWire;
$([IO.File]::ReadAllText((Resolve-EtgmSrc 'SpiceWire.cs')))
public static class WireProtocol { public const uint Magic = 0xDEADBEEF; }
public struct Sample { public byte[] Packet; public int watchCount; public float movementRatio; }
$(Fixture Before)
$(Fixture After)
"@
    $source += @'
public static class Wave4W5 {
    static byte[] seed = new byte[32];
    static byte[] sink;
    static void Same(byte[] a, byte[] b) {
        if (a.Length != b.Length) throw new Exception("length");
        for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) throw new Exception("offset "+i);
    }
    static long Measure(int path, bool after, bool client) {
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (uint i=0;i<10000;i++)
            sink = after ? After.Encode(path,i,-1.25f,client,seed) : Before.Encode(path,i,-1.25f,client,seed);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Run() {
        for(int i=0;i<seed.Length;i++) seed[i]=(byte)(i+1);
        byte[] original=(byte[])seed.Clone();
        string[] names={"Superhot","Meduzi","Spice","RoomLighting"};
        uint[] bits={0,1,65535,65536,0x80000000,0x7fffffff,0xffffffff,0x7fc12345,
                     0xffc45678,0x7f800000,0xff800000,0x7f7fffff,0xff7fffff,0xbf800000};
        for(int p=0;p<4;p++) foreach(bool c in new bool[]{false,true}) {
            foreach(uint n in bits) {
                float f=BitConverter.ToSingle(BitConverter.GetBytes(n),0);
                byte[] a=Before.Encode(p,n,f,c,seed), b=After.Encode(p,n,f,c,seed);
                Same(a,b);
                byte[] d=After.Encode(p,n,f,c,seed);
                b[0]^=255;
                Same(a,d);
                Same(original,seed);
            }
            if(p==0 || p==3) for(int len=0;len<=20;len++) {
                byte[] tiny=new byte[len];
                Type oldError=null, newError=null;
                try { Before.Encode(p,1,1,c,tiny); } catch(Exception ex){oldError=ex.GetType();}
                try { After.Encode(p,1,1,c,tiny); } catch(Exception ex){newError=ex.GetType();}
                if(oldError!=newError) throw new Exception("boundary "+len);
            }
            Measure(p,false,c); Measure(p,true,c);
            long oldBytes=Measure(p,false,c), newBytes=Measure(p,true,c);
            Console.WriteLine("{0} client={1} 10000 calls: {2} -> {3} B",names[p],c,oldBytes,newBytes);
            if(newBytes>=oldBytes) throw new Exception("no allocation improvement");
        }
        GC.KeepAlive(sink);
    }
}
'@
    Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+'
    [Wave4W5]::Run()
} finally { Pop-Location }
