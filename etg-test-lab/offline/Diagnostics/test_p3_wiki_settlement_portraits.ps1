# Offline C# 5 exercise of the production portrait cache, using a small Unity test double.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$source = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerWikiPortraits.cs'))
if ($source -cmatch '\bpartial\s+class\s+EtgMultiplayerPlugin\b') { throw 'Portraits still owns a plugin partial' }

$fixture = @'
namespace UnityEngine
{
    public class Object
    {
        internal bool Destroyed;
        internal static int DestroyCalls;
        public static void Destroy(Object value) { ++DestroyCalls; value.Destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            if (object.ReferenceEquals(a, b)) return true;
            if (object.ReferenceEquals(a, null)) return b.Destroyed;
            if (object.ReferenceEquals(b, null)) return a.Destroyed;
            return false;
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return object.ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Texture : Object {}
    public enum TextureFormat { RGBA32 }
    public enum FilterMode { Point, Bilinear }
    public enum TextureWrapMode { Repeat, Clamp }
    public enum Decode { Success, Reject, Throw }

    public sealed class Texture2D : Texture
    {
        internal static int Created, Loads;
        internal static Decode Next;
        internal static Texture2D Last;
        internal readonly bool CorrectConstructor;
        internal bool Readable;
        internal byte[] Payload;
        public string name;
        public FilterMode filterMode = FilterMode.Bilinear;
        public TextureWrapMode wrapMode = TextureWrapMode.Repeat;
        public Texture2D(int w, int h, TextureFormat format, bool mipmaps)
        {
            ++Created;
            Last = this;
            CorrectConstructor = w == 2 && h == 2 && format == TextureFormat.RGBA32 && !mipmaps;
        }
        public bool LoadImage(byte[] data, bool markNonReadable)
        {
            ++Loads;
            Payload = data;
            Readable = !markNonReadable;
            Decode mode = Next;
            Next = Decode.Success;
            if (mode == Decode.Throw) throw new InvalidOperationException("injected LoadImage exception");
            return mode != Decode.Reject;
        }
    }
}

namespace EtgMultiplayer
{
    using UnityEngine;

    public static class WikiPortraitProbe
    {
        private static readonly int[] ids = { 0, 1, 2, 5, 6, 7, 8, 9, 10 };
        private static readonly int[] sizes = { 480, 631, 175, 579, 530, 372, 255, 3640, 352 };
        private static readonly int[] widths = { 102, 102, 102, 102, 102, 108, 108, 98, 38 };
        private static readonly int[] heights = { 102, 101, 102, 102, 102, 108, 108, 98, 38 };
        private static int checks;

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            ++checks;
        }

        private static int Big32(byte[] b, int i)
        {
            return b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3];
        }

        private static bool Png(byte[] b, int i)
        {
            return b != null && b.Length == sizes[i]
                && Big32(b, 0) == unchecked((int)0x89504E47) && Big32(b, 4) == 0x0D0A1A0A
                && Big32(b, 8) == 13 && Big32(b, 12) == 0x49484452
                && Big32(b, 16) == widths[i] && Big32(b, 20) == heights[i]
                && Big32(b, b.Length - 12) == 0 && Big32(b, b.Length - 8) == 0x49454E44;
        }

        private static bool Hot(Texture[] expected, int count)
        {
            for (int n = 0; n < count; ++n)
            {
                int i = n % ids.Length;
                Texture t;
                if (!WikiSettlementPortraits.TryGet(ids[i], out t) || !object.ReferenceEquals(t, expected[i])) return false;
                if (WikiSettlementPortraits.TryGet(-1, out t) || !object.ReferenceEquals(t, null)) return false;
            }
            return true;
        }

        public static string Run()
        {
            Type type = typeof(WikiSettlementPortraits);
            Check(type.FullName == "EtgMultiplayer.WikiSettlementPortraits" && type.IsNotPublic
                && !type.IsNested && type.IsAbstract && type.IsSealed, "expected namespace-level internal static type");

            Texture t;
            foreach (int key in new int[] { int.MinValue, -1, 3, 4, 11, 255, int.MaxValue })
            {
                t = new Texture();
                Check(!WikiSettlementPortraits.TryGet(key, out t) && object.ReferenceEquals(t, null), "unsupported key " + key);
            }
            Check(Texture2D.Created == 0 && Texture2D.Loads == 0, "unknown keys must not allocate/decode textures");

            Texture2D.Next = Decode.Reject;
            Check(!WikiSettlementPortraits.TryGet(0, out t) && object.ReferenceEquals(t, null), "LoadImage rejection");
            Check(UnityEngine.Object.DestroyCalls == 1 && Texture2D.Last.Destroyed, "rejected image must be destroyed");
            Texture2D.Next = Decode.Throw;
            Check(!WikiSettlementPortraits.TryGet(1, out t) && object.ReferenceEquals(t, null), "decode exception");
            Check(Texture2D.Created == 2 && Texture2D.Loads == 2, "both failure paths reached decoder");

            Texture[] expected = new Texture[ids.Length];
            for (int i = 0; i < ids.Length; ++i)
            {
                int key = ids[i], before = Texture2D.Created, loads = Texture2D.Loads;
                Check(WikiSettlementPortraits.TryGet(key, out t) && t != null, "first success " + key);
                Texture2D image = (Texture2D)t;
                Check(Texture2D.Created == before + 1 && Texture2D.Loads == loads + 1, "exactly one cold decode " + key);
                Check(image.CorrectConstructor && image.Readable, "constructor / readability " + key);
                Check(Png(image.Payload, i), "embedded PNG " + key);
                Check(image.filterMode == FilterMode.Point && image.wrapMode == TextureWrapMode.Clamp
                    && image.name == "EtgmWikiPortrait_" + key, "display settings " + key);
                expected[i] = t;
            }

            UnityEngine.Object.Destroy(expected[0]);
            int created = Texture2D.Created, decoded = Texture2D.Loads;
            Check(WikiSettlementPortraits.TryGet(0, out t) && t != null && !object.ReferenceEquals(t, expected[0]), "recreate destroyed cached texture");
            Check(Texture2D.Created == created + 1 && Texture2D.Loads == decoded + 1, "one replacement decode");
            expected[0] = t;
            created = Texture2D.Created; decoded = Texture2D.Loads;
            Check(Hot(expected, 4096), "warmup identity / miss");
            const int count = 20000;
            long start = GC.GetAllocatedBytesForCurrentThread();
            bool ok = Hot(expected, count);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(ok && created == Texture2D.Created && decoded == Texture2D.Loads, "hot cache changed identity or allocated/decoded another texture");
            Check(bytes == 0, "managed hot-path allocation: " + bytes + " B");
            return "PASS WikiSettlementPortraits: " + checks + " checks; 9 embedded PNGs; 7 unsupported keys; reject/throw/retry/destroy; "
                + count + " hits + " + count + " misses = " + bytes + " B (CoreCLR, Unity stub).";
        }
    }
}
'@
Add-Type -TypeDefinition ($source + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/optimize+' -ErrorAction Stop
[EtgMultiplayer.WikiPortraitProbe]::Run()
