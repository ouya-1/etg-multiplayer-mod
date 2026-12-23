$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C $root ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
$fileName = 'EtgMultiplayerShrineRules.cs'
$path = Resolve-EtgmSrc $fileName '1639cf57'
$old = (git -C $root show "1639cf57:$path") -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'Missing baseline' }
$new = Get-Content -LiteralPath (Resolve-EtgmSrc $fileName) -Raw
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Temporary array remains' }

# Stand-ins only for external dependencies, shared by both isolated versions.
$fixture = @'
using System;
using System.Collections.Generic;
using A = Before.EtgMultiplayer;
using B = After.EtgMultiplayer;
public class ShrineMeta
{
    public const int MaxUseEntries = 4096, MaxUseCount = 255, DonationMaskAll = 63;
    public byte beholsterDonationMask;
    public Dictionary<int,byte> usesByShrine = new Dictionary<int,byte>();
}
public struct PacketSlice
{
    readonly byte[] data;
    public PacketSlice(byte[] value) { data = value; }
    public int Length { get { return data == null ? 0 : data.Length; } }
    public byte this[int i] { get { return data[i]; } }
    public float ReadSingle(int i) { return BitConverter.ToSingle(data,i); }
    public int ReadInt32(int i) { return BitConverter.ToInt32(data,i); }
    public uint ReadUInt32(int i) { return BitConverter.ToUInt32(data,i); }
    public ushort ReadUInt16(int i) { return BitConverter.ToUInt16(data,i); }
}
public static class ShrineWireTest
{
    static void Equal(byte[] expected, byte[] actual, int size)
    {
        if (expected.Length != size || actual.Length != size) throw new Exception("size");
        for (int i=0; i<size; i++)
            if (expected[i]!=actual[i]) throw new Exception("mismatch at " + i);
    }

    static long Measure(Func<byte[]> make)
    {
        const int count = 20000;
        for (int i=0; i<5000; i++) GC.KeepAlive(make());
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<count; i++) GC.KeepAlive(make());
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    static void Check(string name, int size, Func<byte[]> before, Func<byte[]> after)
    {
        byte[] original = before(), packet = after(), other = after();
        Equal(original, packet, size);
        other[0] ^= 255;
        Equal(original, packet, size);
        for (int n=0; n<=size+1; n++)
        {
            byte[] sample = (byte[])packet.Clone();
            Array.Resize(ref sample, n);
            bool a = size==31 ? A.ShrineRules.IsStateShape(sample,255) : A.ShrineRules.IsUseShape(sample,255);
            bool b = size==31 ? B.ShrineRules.IsStateShape(sample,255) : B.ShrineRules.IsUseShape(sample,255);
            if (a!=b || b!=(n==size)) throw new Exception(name+" length "+n);
        }
        long x = Measure(before), y = Measure(after);
        if (y>=x || y!=Measure(()=>new byte[size])) throw new Exception(name+" allocation");
        Console.WriteLine("{0}: {1} -> {2} B/packet",name,x/20000.0,y/20000.0);
    }

    public static void Run()
    {
        var oldChest = new A.ShrineChestResult { prefab=7, lootKind=2, chestType=1, identifier=2, stateFlags=9 };
        var newChest = new B.ShrineChestResult { prefab=7, lootKind=2, chestType=1, identifier=2, stateFlags=9 };
        float[] values = { 0f, -0f, -123.75f, float.MinValue, float.MaxValue, float.Epsilon,
            float.PositiveInfinity, float.NegativeInfinity, float.NaN, BitConverter.Int32BitsToSingle(0x7fc12345) };
        int[] ids = { int.MinValue, -1, 0, 1, int.MaxValue };
        for (int i=0; i<values.Length; i++)
        {
            float x=values[i], y=values[(i+1)%values.Length];
            int id=ids[i%ids.Length];
            uint u=unchecked((uint)id);
            oldChest.flags=newChest.flags=(ushort)u;
            oldChest.x=newChest.x=x;
            oldChest.y=newChest.y=y;
            oldChest.z=newChest.z=-x;
            Equal(A.ShrineRules.BuildUse(255,255,id,u,x,y,~u,255,u),
                  B.ShrineRules.BuildUse(255,255,id,u,x,y,~u,255,u),32);
            Equal(A.ShrineRules.BuildState(255,0,id,0,u,255,255,~u,255,u,~u),
                  B.ShrineRules.BuildState(255,0,id,0,u,255,255,~u,255,u,~u),31);
            Equal(A.ShrineRules.BuildChestResult(255,3,id,u,x,y,(A.ShrineOutcome)1,~u,oldChest),
                  B.ShrineRules.BuildChestResult(255,3,id,u,x,y,(B.ShrineOutcome)1,~u,newChest),51);
        }
        oldChest.flags=newChest.flags=127;
        oldChest.x=newChest.x=1;
        oldChest.y=newChest.y=2;
        oldChest.z=newChest.z=3;
        Check("Use",32,()=>A.ShrineRules.BuildUse(255,3,1,2,-1,2,1,0,3),
                       ()=>B.ShrineRules.BuildUse(255,3,1,2,-1,2,1,0,3));
        Check("State",31,()=>A.ShrineRules.BuildState(255,0,1,0,2,3,0,3,63,5,4),
                         ()=>B.ShrineRules.BuildState(255,0,1,0,2,3,0,3,63,5,4));
        Check("Chest",51,()=>A.ShrineRules.BuildChestResult(255,3,1,2,-32768,32767,(A.ShrineOutcome)1,3,oldChest),
                         ()=>B.ShrineRules.BuildChestResult(255,3,1,2,-32768,32767,(B.ShrineOutcome)1,3,newChest));
    }
}
'@
Add-Type -TypeDefinition "$fixture
namespace Before {
$old
}
namespace After {
$new
}" -CompilerOptions '/langversion:5','/optimize+'
[ShrineWireTest]::Run()
