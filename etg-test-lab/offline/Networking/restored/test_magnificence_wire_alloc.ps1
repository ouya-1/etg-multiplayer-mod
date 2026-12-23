# Offline packet builders and input length gates. No game assemblies required.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$path = 'EtgMultiplayerMagnificence.cs'
$baseline = git -C "$PSScriptRoot/.." show "56b4fe47:src/$path"
if ($LASTEXITCODE) { throw 'Cannot load baseline' }
$baseline = $baseline -join "`n"
$current = Get-Content (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) $path) -Raw
if ([regex]::Matches($baseline, 'BitConverter\.GetBytes\(').Count -ne 12 -or
    $current.Contains('BitConverter.GetBytes(')) { throw 'Unexpected GetBytes count' }

function Extract([string]$src, [string]$name) {
    $parts = foreach ($method in 'BuildMagnificenceStatePacket','BuildMagnificenceReportPacket',
                                  'AcceptMagnificenceState','HandleMagnificencePickupPacket') {
        $m = [regex]::Match($src, "(?ms)^        private (?:void|byte\[\]) $method\(.*?^        }")
        if (!$m.Success) { throw "Missing $method" }
        # Both snapshots use the same flat packet fixture and seed values.
        $m.Value.Replace('magnificenceLocalState.','')
    }
    $word = [regex]::Match($src,'(?ms)^        \[StructLayout\(LayoutKind.Explicit\)\]\s+private struct MagnificenceWord.*?^        }').Value
    $constants = [regex]::Matches($src,'(?m)^        private const \w+ (?:Msg)?Magnificence\w+ = [^;]+;').Value
    @"
public class $name : PacketFields {
$($constants -join "`n")
$word
$($parts -join "`n")
    public override byte[] Build(bool state) {
        return state ? BuildMagnificenceStatePacket() : BuildMagnificenceReportPacket();
    }
    public override bool Accept(bool state, byte[] packet) {
        if (state) AcceptMagnificenceState(packet);
        else HandleMagnificencePickupPacket(1, packet);
        return magnificenceStateApplies != 0 || report;
    }
}
"@
}

$code = @'
using System;
using System.Globalization;
using MagnificenceWire=EtgMultiplayer.MagnificenceWire;
using System.Runtime.InteropServices;

public static class Mathf {
    public static int Max(int a,int b) { return Math.Max(a,b); }
    public static float Clamp(float x,float a,float b) { return Math.Min(Math.Max(x,a),b); }
}
public abstract class PacketFields {
    // Stand-ins for shared plugin members, identical in both builds.
    protected const int MaxPeers = 3;
    protected const uint Magic = 0x89abcdef;
    protected const byte ProtocolRevision = 255;
    protected byte magnificenceRunEpoch = 1, magnificenceLocalLedger = 255, magnificenceAdoptedEpoch = 1;
    protected long magnificencePickupsApplied, magnificenceStateReceives, magnificenceStateApplies, magnificenceLogged;
    protected uint magnificenceRevision, magnificenceLocalSeq;
    protected float magnificenceItem, magnificenceGenerated, magnificenceLocalSum;
    protected float[] magnificenceAcceptedSum = new float[4];
    protected int magnificenceFloor, myFloor, magnificenceLocalLastPickupId, mySlot, magnificenceReportedFloor;
    protected bool magnificenceHaveState, magnificenceRunActive, report;
    protected void ClearMagnificenceLocalLedger() {}
    protected void MirrorMagnificenceToNative() {}
    protected void LogBoth(string msg) {}
    protected void AcceptMagnificenceReport(int slot,byte epoch,byte ledger,float sum,uint seq,int floor,int id) {
        report = true;
    }
    public abstract byte[] Build(bool state);
    public abstract bool Accept(bool state,byte[] packet);
    public void Seed(float[] values,int i,int n) {
        magnificenceItem = magnificenceLocalSum = values[i];
        magnificenceGenerated = values[(i+1)%values.Length];
        for(int j=0;j<4;j++) magnificenceAcceptedSum[j] = values[(i+j+2)%values.Length];
        magnificenceRevision = magnificenceLocalSeq = unchecked((uint)n);
        magnificenceFloor = myFloor = magnificenceLocalLastPickupId = n;
        magnificencePickupsApplied = n < 0 ? long.MinValue + (n + 2147483648L) : long.MaxValue - n;
    }
}
public static class MagnificenceWireTest {
    static void Equal(byte[] a, byte[] b,int size) {
        if(a.Length != size || b.Length != size || ReferenceEquals(a,b)) throw new Exception("length or alias");
        for(int j=0;j<size;j++) if(a[j]!=b[j]) throw new Exception("offset "+j);
    }
    static long Measure(PacketFields p, bool state) {
        for(int j=0;j<4096;j++) GC.KeepAlive(p.Build(state));
        long start = GC.GetAllocatedBytesForCurrentThread();
        for(int j=0;j<65536;j++) GC.KeepAlive(p.Build(state));
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Run() {
        float[] values = {0f, BitConverter.Int32BitsToSingle(int.MinValue), -1.25f,
            float.MinValue,float.MaxValue,float.Epsilon,float.NaN,BitConverter.Int32BitsToSingle(0x7fc01234),
            float.PositiveInfinity,float.NegativeInfinity};
        foreach(bool state in new bool[]{true,false}) {
            int size = state ? 44 : 24;
            PacketFields a = new Original(), b = new Updated();
            byte[] valid = a.Build(state);
            foreach(int len in new int[]{-1,0,size-1,size,size+1,65536}) {
                byte[] data = len < 0 ? null : new byte[len];
                if(data!=null) Array.Copy(valid,data,Math.Min(size,len));
                if(new Original().Accept(state,data)!=(len==size) || new Updated().Accept(state,data)!=(len==size))
                    throw new Exception("input length "+len);
            }
            foreach(int n in new int[]{int.MinValue,-1,0,1,int.MaxValue})
                for(int i=0;i<values.Length;i++) {
                    a.Seed(values,i,n); b.Seed(values,i,n);
                    byte[] expected = a.Build(state), first = b.Build(state), second = b.Build(state);
                    Equal(expected,first,size); Equal(first,second,size);
                    first[size-1] ^= 255;
                    Equal(expected,second,size);
                }
            long before = Measure(a,state), after = Measure(b,state);
            Console.WriteLine("{0}: {1} -> {2} B/packet",state?"state":"report",before/65536.0,after/65536.0);
            if(after>=before) throw new Exception("no allocation reduction");
        }
    }
}
'@
$code += [IO.File]::ReadAllText((Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) 'MagnificenceWire.cs'))
$code += "`n" + (Extract $baseline Original) + "`n" + (Extract $current Updated)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[MagnificenceWireTest]::Run()
