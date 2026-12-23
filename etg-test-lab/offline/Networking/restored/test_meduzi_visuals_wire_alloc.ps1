function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerMeduziVisuals.cs'
$before = (git -C $root show "56b4fe47:src/$file") -join "`n"
if ($LASTEXITCODE) { throw 'Missing baseline' }
$after = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root $file)
if ([regex]::Matches($before,'BitConverter\.GetBytes\(').Count -ne 13 -or
    $after.Contains('BitConverter.GetBytes(')) { throw 'Unexpected GetBytes count' }

function Slice([string]$src, [string]$start, [string]$end) {
    $i = $src.IndexOf($start)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $src.IndexOf($end, $i)
    if ($j -lt 0) { throw "Missing $end" }
    $src.Substring($i, $j-$i)
}

# Compile the actual packet blocks. External constants and Unity objects are
# stand-ins shared by both versions; vary sizes to exercise copy bounds.
function Codec($name, $src, $helper) {
    $visual = Slice $src 'byte[] packet = new byte[MeduziPresentationWire.StateSize]' 'TraceMeduziVisualBody('
    $event = Slice $src 'byte[] packet = new byte[MeduziPresentationWire.EventSize]' 'BroadcastWorldPacket('
    $guard = Slice $src 'if (actor == null || !TryFindEnemyActor(actor, out id)' 'byte[] packet = new byte[MeduziPresentationWire.EventSize]'
    $counter = if ($name -eq 'Current') {
        (Slice $src 'private sealed class MeduziEventSequenceCore' 'private uint meduziSequence {') + @'
    public override uint meduziSequence {
        get { return meduziEventSequenceCore.Current; }
        set { typeof(MeduziEventSequenceCore).GetField("lastMeduziEventSequence", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(meduziEventSequenceCore,value); }
    }
'@
    }
    $guard = $guard.Replace('return;', 'return null;')
    @"
class $name : Inputs {
    $helper
    $counter
    public override byte[] Pack(bool distortion) {
        int id;
        if (distortion) {
            $guard
            $event
            return packet;
        } else {
            id = inputId;
            $visual
            return packet;
        }
    }
}
"@
}
$helper = Slice $after '[StructLayout(LayoutKind.Explicit)]' 'private const byte MedGunHand'
$code = @'
using System;
using System.Runtime.InteropServices;
static class MeduziPresentationWire {
    public static int StateSize = 28, EventSize = 40;
    public const uint Magic = 0xfedcba98;
    public const byte StateMessage = 11, EventMessage = 12, StoneDistortion = 7;
}
class Crawl {
    public int spriteId;
    public Crawl transform { get { return this; } }
    public Crawl eulerAngles { get { return this; } }
    public float z;
}
abstract class Inputs {
    protected const byte ProtocolRevision = 255, flags = 0xaa, state = 0x55;
    protected object actor = new object();
    public int inputId;
    public virtual uint meduziSequence { get; set; }
    public Crawl crawl;
    public bool crawlVisible;
    public float shadow, duration, intensity, thickness, radius;
    public struct Point { public float x, y; }
    public Point center;
    protected bool TryFindEnemyActor(object unused, out int id) { id = inputId; return true; }
    public abstract byte[] Pack(bool distortion);
}
'@
$code += "`n" + (Codec Old $before '') + "`n" + (Codec Current $after $helper)
$code += @'

public static class MeduziCheck {
    static void Equal(byte[] a, byte[] b) {
        if (a == null || b == null || a.Length != b.Length) throw new Exception("length");
        for (int i = 0; i < a.Length; ++i)
            if (a[i] != b[i]) throw new Exception("byte " + i);
    }
    static long Measure(Inputs codec, bool evt) {
        for (int i=0; i<5000; ++i) codec.Pack(evt);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<50000; ++i) codec.Pack(evt);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    public static void Run() {
        Inputs old = new Old(), now = new Current();
        float[] values = { -1.25f, 0f, BitConverter.Int32BitsToSingle(int.MinValue),
            float.NaN, BitConverter.Int32BitsToSingle(0x7fc12345), float.PositiveInfinity,
            float.NegativeInfinity, float.MinValue, float.MaxValue, float.Epsilon };
        foreach (bool evt in new bool[] { false, true }) {
            int size = evt ? 40 : 28;
            foreach (int id in new int[] { -1, 0, 65535, 65536, int.MinValue, int.MaxValue })
            for (int i=0; i<values.Length; ++i)
            foreach (int mode in new int[] { 0, 1, 2 }) {
                foreach (Inputs c in new Inputs[] { old, now }) {
                    c.inputId = id;
                    c.meduziSequence = i%2==0 ? uint.MaxValue : 0x12345678u;
                    c.shadow = c.duration = values[i];
                    c.center.x = values[(i+1)%values.Length];
                    c.center.y = values[(i+2)%values.Length];
                    c.intensity = values[(i+3)%values.Length];
                    c.thickness = values[(i+4)%values.Length];
                    c.radius = values[(i+5)%values.Length];
                    c.crawlVisible = mode==2;
                    c.crawl = mode==0 ? null : new Crawl { spriteId=id, z=c.radius };
                }
                byte[] a = old.Pack(evt), b = now.Pack(evt);
                if (evt && (id<0 || id>65535)) {
                    if (a!=null || b!=null) throw new Exception("id guard");
                    continue;
                }
                Equal(a,b);
                byte[] next = now.Pack(evt);
                next[0] ^= 255;
                Equal(a,b);
            }
            old.inputId = now.inputId = 65535;
            for (int n=0; n<=size+1; ++n) {
                if (evt) MeduziPresentationWire.EventSize=n;
                else MeduziPresentationWire.StateSize=n;
                byte[] a=null, b=null;
                Type x=null, y=null;
                old.meduziSequence = now.meduziSequence = 5;
                try { a=old.Pack(evt); } catch(Exception e) { x=e.GetType(); }
                try { b=now.Pack(evt); } catch(Exception e) { y=e.GetType(); }
                if (x!=y || (x==null)!=(n>=size) || old.meduziSequence!=now.meduziSequence)
                    throw new Exception("bounds " + n);
                if (x==null) Equal(a,b);
            }
            if (evt) MeduziPresentationWire.EventSize=size;
            else MeduziPresentationWire.StateSize=size;
            // Minimum of three warmed runs excludes one-time runtime overhead.
            long before=long.MaxValue, after=long.MaxValue;
            for (int run=0; run<3; ++run) {
                before=Math.Min(before,Measure(old,evt));
                after=Math.Min(after,Measure(now,evt));
            }
            Console.WriteLine("{0}: {1} -> {2} B/packet",evt?"Event":"State",before/50000.0,after/50000.0);
            if (after>=before) throw new Exception("allocation regression");
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[MeduziCheck]::Run()
