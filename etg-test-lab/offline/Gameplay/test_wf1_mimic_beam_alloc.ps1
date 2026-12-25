#requires -Version 7.0
# Offline C# 5. Compile the real host capture, packet writer and synchronous world
# envelope in memory. Only Unity input, session/peer state and transport are fixtures.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
function Source([string]$suffix) {
    $hits = @(Get-ChildItem (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src) -Recurse -File -Filter "EtgMultiplayer$suffix.cs")
    if ($hits.Count -ne 1) { throw "Missing or ambiguous $suffix" }
    [IO.File]::ReadAllText($hits[0].FullName)
}
function Between([string]$text, [string]$first, [string]$last) {
    $start = $text.IndexOf($first, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing start: $first" }
    $end = $text.IndexOf($last, $start + $first.Length, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Missing end: $last" }
    $text.Substring($start, $end - $start)
}

$capture = Source 'MimicBeam'
$wire = Source 'MimicBeamWire'
$ownership = Source 'GunSoulResetOwnershipCore'
$enemyRecovery = Source 'EnemyReplicaRecoveryCore'
$world = Source 'World'
$protocol = Source 'Protocol'
$projectile = Source 'ProjectileWire'
if ($capture -notmatch 'void ClearMimicBeams\(\)\s*\{\s*ClearMimicBeamScratch\(\);') {
    throw 'Missing session/floor scratch reset'
}
$members = @(
    Between $capture 'private sealed class HostMimicBeam' 'private sealed class MimicBeamPending'
    Between $capture 'private readonly HashSet<int> hostMimicBeamCandidates' 'private readonly Dictionary<ulong, MimicBeamPending>'
    Between $capture 'private sealed class MimicBeamState' 'private readonly Dictionary<int, MimicBeamView>'
    Between $capture 'public void CaptureMimicBeam(' '// ---- client'
    'sealed class ResetOwner { internal Reset gunSoulReset;'
    Between $ownership 'internal void BufferWorldPacket(' 'private sealed class GunSoulResetPlan'
    '}'
    Between $world 'private byte[] WrapWorldPacket(' '// A pose is floor state'
    Between $world 'private ushort CurrentWorldFloor(' 'private bool BroadcastWorldPacket('
    Between $world 'private bool BroadcastWorldPacket(' 'private void SendWorldPacket('
) -join [Environment]::NewLine
$envelope = @(
    Between $protocol '[ThreadStatic] private static Guid cachedWireSessionId;' 'public static byte[] Write(byte[] inner'
    [regex]::Match($protocol, '(?ms)^        internal static void WriteInto\(byte\[\] packet, byte\[\] inner, byte scope,.*?^        \}').Value
) -join [Environment]::NewLine
$constants = [regex]::Matches($protocol, '(?m)^        public const \w+ (?:Magic|MaxInnerPayload|EnvelopeSize|DatagramBudget|ReservedMustBeZero|MsgWorldEnvelope|ScopeRun|ScopeFloor|Offset(?:Magic|EnvelopeType|Scope|Floor|SessionEpoch|WireSessionId|OriginBinding|InnerLength|Reserved)) = [^;]+;').Value -join [Environment]::NewLine

# Count calls only in this compilation, not in the product.
$wire = $wire -replace '(public static bool ValidGeometry\(Frame frame\)\s*\{)', '$1 Probe.Validations++;'
$wire = $wire -replace '(internal static int FragmentCountValidated\(Frame frame\)\s*\{)', '$1 Probe.Counts++;'

$fixture = @'
namespace WF1.EtgMultiplayer {
using System;
using System.Collections.Generic;
using System.IO;
using Frame = MimicBeamWire.Frame;

static class WireProtocol {
    PROTOCOL_CONSTANTS
    public static byte WorldEnvelopeScope(byte[] inner) { return ScopeFloor; }
}
static class EnvelopeCodec {
    ENVELOPE_MEMBERS
}
public sealed class Probe {
    class MimicBeamTemplate {} struct StatusLogSample {}
    public static int Validations, Counts;
    const byte ProtocolRevision = 255;
    const uint Collection = 0xFEDCBA98u;
    const string LongName = "ABCDEFGHIJKLMNOPQRSTUVWX";
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    static void Same(byte[] a, byte[] b) {
        Check(a != null && a.Length == b.Length, "wrong packet length");
        for (int k = 0; k < a.Length; k++)
            if (a[k] != b[k]) throw new Exception("wire mismatch at offset " + k);
    }

    // Independent legacy layout: little-endian BinaryWriter, not production helpers.
    static int Chunks(Frame f) {
        return !f.IsVisible ? 1 : Math.Max((f.Vertices.Length+43)/44, (f.Indices.Length+65)/66);
    }
    static int Round(float v) { return (int)Math.Round(v, MidpointRounding.AwayFromZero); }
    static byte[] Reference(Frame f, int chunk) {
        int nv = f.IsVisible ? f.Vertices.Length : 0, ni = f.IsVisible ? f.Indices.Length : 0;
        int sv = Math.Min(nv, chunk*44), si = Math.Min(ni, chunk*66);
        int vc = Math.Min(44, nv-sv), ic = Math.Min(66, ni-si);
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream)) {
            w.Write(0x4D475445u); w.Write((byte)0xBA); w.Write(f.Flags);
            w.Write((byte)255); w.Write((byte)Chunks(f)); w.Write(f.Sequence);
            w.Write(f.EnemyId); w.Write(f.SpriteId); w.Write(f.Collection);
            w.Write(f.X); w.Write(f.Y); w.Write(f.Z); w.Write(f.Radius);
            w.Write(f.ScaleX); w.Write(f.ScaleY); w.Write(f.ScaleZ);
            w.Write(f.Layer); w.Write(f.Shader);
            string name = f.SortingLayerName ?? "";
            for (int i=0; i<24; i++) w.Write(i < name.Length ? (byte)name[i] : (byte)0);
            w.Write((short)Round(f.SortingOrder));
            w.Write(f.ColorR); w.Write(f.ColorG); w.Write(f.ColorB); w.Write(f.ColorA);
            w.Write((byte)chunk); w.Write(f.EmitterSlot);
            w.Write((ushort)nv); w.Write((ushort)ni); w.Write((ushort)sv);
            w.Write((ushort)si); w.Write((ushort)vc); w.Write((ushort)ic);
            w.Write(new byte[10]);
            for (int i=sv; i<sv+vc; i++) {
                MimicBeamVertex v = f.Vertices[i];
                w.Write((short)Round(v.X*64)); w.Write((short)Round(v.Y*64)); w.Write((short)Round(v.Z*64));
                w.Write((ushort)Round(v.U*65535)); w.Write((ushort)Round(v.V*65535));
                w.Write(v.R); w.Write(v.G); w.Write(v.B); w.Write(v.A);
                w.Write((short)Round(v.NX*32767)); w.Write((short)Round(v.NY*32767)); w.Write((short)Round(v.NZ*32767));
            }
            for (int i=si; i<si+ic; i++) w.Write(f.Indices[i]);
            return stream.ToArray();
        }
    }

    // Stub inputs supply already-normalized normals and exactly representable translations.
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a; y=b; z=c; }
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public Vector3 normalized { get { return this; } }
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float horizontal,float vertical) { x=horizontal; y=vertical; }
    }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte red,byte green,byte blue,byte alpha) { r=red; g=green; b=blue; a=alpha; }
    }
    public struct Quaternion { public static Quaternion identity; }
    public struct Matrix4x4 {
        public Matrix4x4 inverse { get { return this; } }
        public Matrix4x4 transpose { get { return this; } }
        public Vector3 MultiplyVector(Vector3 p) { return p; }
    }
    public class Transform {
        public Vector3 position, localScale;
        public Quaternion rotation;
        public Matrix4x4 localToWorldMatrix;
        public Vector3 TransformPoint(Vector3 p) { return new Vector3(p.x+position.x,p.y+position.y,p.z+position.z); }
    }
    public class Mesh {
        public Frame data;
        public Vector3[] vertices, normals;
        public Color32[] colors32;
        public Vector2[] uv;
        public int[] triangles;
        public void Clear() { vertices=normals=null; colors32=null; uv=null; triangles=null; }
        public void RecalculateBounds() {}
        public int vertexCount { get { return data.Vertices.Length; } }
        public void GetVertices(List<Vector3> list) {
            foreach (var v in data.Vertices) list.Add(new Vector3(v.X,v.Y,v.Z));
        }
        public void GetUVs(int slot,List<Vector2> list) {
            foreach (var v in data.Vertices) list.Add(new Vector2 { x=v.U,y=v.V });
        }
        public void GetColors(List<Color32> list) {
            foreach (var v in data.Vertices) list.Add(new Color32 { r=v.R,g=v.G,b=v.B,a=v.A });
        }
        public void GetNormals(List<Vector3> list) {
            foreach (var v in data.Vertices) list.Add(new Vector3(v.NX,v.NY,v.NZ));
        }
        public void GetTriangles(List<int> list,int slot) {
            foreach (var i in data.Indices) list.Add(i);
        }
    }
    public class GameObject { public bool activeInHierarchy=true; public int layer=7; public Transform transform=new Transform(); }
    public class MeshFilter { public Transform transform=new Transform(); public Mesh sharedMesh=new Mesh(); }
    public class MeshRenderer {
        public bool enabled=true;
        public GameObject gameObject=new GameObject();
        public string sortingLayerName;
        public int sortingOrder=-321;
    }
    public class SpriteCollection { public string name="test"; }
    public class tk2dBaseSprite { public int spriteId=0xabcd; public SpriteCollection Collection=new SpriteCollection(); }
    public class Component {
        public MeshFilter filter=new MeshFilter();
        public MeshRenderer renderer=new MeshRenderer();
        public tk2dBaseSprite sprite=new tk2dBaseSprite();
        public Transform transform { get { return filter.transform; } }
        public T GetComponent<T>() where T:class {
            if (typeof(T)==typeof(MeshFilter)) return filter as T;
            if (typeof(T)==typeof(MeshRenderer)) return renderer as T;
            return sprite as T;
        }
    }
    public class BasicBeamController:Component {
        public enum BeamState { Firing }
        public BeamState State=BeamState.Firing;
        public bool HitsPlayers=true;
    }
    public class AIBeamShooter {}
    public class Health { public bool IsDead; }
    public class AIActor {
        public GameObject gameObject=new GameObject();
        public Health healthHaver;
        public object CompanionOwner;
        public bool IsGone;
        public T[] GetComponents<T>() { throw new Exception("unexpected shooter lookup"); }
    }
    class EnemyState { public int floor; public AIActor actor; public bool hasCapturedBeam; }
    readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    static class Time { public static float unscaledTime; }
    static class Mathf { public static float Clamp01(float v) { return Math.Max(0f,Math.Min(v,1f)); } }
    static class BossChildrenWire { public static uint Key(string name) { return Collection; } }
    static bool CanCreateEnemyDummies() { return true; }
    static bool HasCapturedEnemyBeam(AIActor actor) { return true; }
    readonly AIActor actor=new AIActor();

    bool sessionStarted=true, hosting=true, IsClient;
    int myFloor=3, hostFloorCounter=3;
    readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();
    uint sessionEpoch=1;
    Guid wireSessionId=Guid.NewGuid();
    class Reset { public bool worldStarted; public Reset frame; public int phase; public List<byte[]> worldPackets; }
    readonly ResetOwner gunSoulResetOwnership = new ResetOwner();
    Reset gunSoulReset { get { return gunSoulResetOwnership.gunSoulReset; } }
    static class GunSoulResetWire { public const byte Message=1, AckMessage=2; }
    bool IsWorldSessionEnvelopeReady() { return true; }
    uint LocalOriginBinding() { return 1; }
    byte[] WrapWithScope(byte[] inner, ushort floor, byte scope) { throw new Exception("unexpected retained envelope"); }
    HOST_MEMBERS

    // Reenter before any envelope copy, like a coalescer that flushes mid-enqueue.
    Action onBorrow;
    bool TryCoalesceWorldBroadcast(byte[] inner) {
        if (onBorrow != null) {
            Action cb = onBorrow;
            onBorrow = null;
            var snapshot = (byte[])inner.Clone();
            cb();
            Same(inner,snapshot);
        }
        return false; // exercise production envelope copy + return
    }
    int packets;
    long payload;
    bool measuring;
    readonly Dictionary<ushort,Frame> expected = new Dictionary<ushort,Frame>();
    void BroadcastPacket(byte[] wrapped) {
        packets++;
        payload += wrapped.Length-36;
        if (measuring) return;
        var body = new byte[wrapped.Length-36];
        Buffer.BlockCopy(wrapped,36,body,0,body.Length);
        Check(BitConverter.ToUInt16(wrapped,32)==body.Length, "envelope length");
        Same(body,Reference(expected[BitConverter.ToUInt16(body,12)],body[80]));
        Check(MimicBeamWire.ValidFragment(body,255), "decoder rejected host fragment");
    }

    class Sample {
        public Frame f;
        public BasicBeamController beam;
        public Sample(ushort id,int nv,int ni,string name) {
            f = new Frame { EnemyId=id,Sequence=1 };
            if (nv==0) return;
            f.Flags=17; f.SpriteId=0xabcd; f.Collection=Collection;
            f.Layer=7; f.SortingOrder=-321; f.SortingLayerName=name;
            f.X=-1.5f; f.Y=0.125f; f.Z=2.5f; f.Radius=2;
            f.Vertices=new MimicBeamVertex[nv];
            f.Indices=new ushort[ni];
            for (int i=0; i<nv; i++) f.Vertices[i] = new MimicBeamVertex {
                X=((i+id)%123-60)/128f, Y=-2f, Z=0.25f, U=(i%5)*0.25f, V=(i%3)*0.5f,
                NX=0.6f, NY=-0.8f, R=(byte)i, G=(byte)(255-i), B=(byte)id, A=193
            };
            for (int i=0; i<ni; i++) f.Indices[i]=(ushort)((i*7+id)%nv);
            beam=new BasicBeamController();
            beam.filter.sharedMesh.data=f;
            beam.filter.transform.position=new Vector3(f.X,f.Y,f.Z);
            beam.renderer.sortingLayerName=name;
        }
    }
    void Drive(Sample s) {
        // Just over 50 ms to avoid float rounding undershooting the sample gate.
        Time.unscaledTime += 0.05001f;
        if (!measuring) {
            s.f.Sequence = mimicBeamState.mimicBeamSequence + 1;
            if (s.f.Sequence==0) s.f.Sequence=1;
            expected[s.f.EnemyId]=s.f;
        }
        CaptureMimicBeam(s.f.EnemyId,actor,null,s.beam);
    }
    void Verify(Sample s) {
        int v=Validations, c=Counts, n=packets;
        Drive(s);
        Check(Validations-v==1 && Counts-c==1, "host must validate and count once");
        Check(packets-n==Chunks(s.f), "fragment count");
        for (int i=0; i<Chunks(s.f); i++) {
            var packet=MimicBeamWire.Encode(s.f,255,i);
            Same(packet,Reference(s.f,i));
            Check(!ReferenceEquals(packet,MimicBeamWire.Encode(s.f,255,i)), "public packet ownership");
            Frame decoded;
            Check(MimicBeamWire.TryRead(packet,255,out decoded) && decoded.Sequence==s.f.Sequence, "decode");
        }
        Check(MimicBeamWire.Encode(s.f,255,-1)==null && MimicBeamWire.Encode(s.f,255,Chunks(s.f))==null, "chunk bounds");
    }

    void Cases() {
        var a=new Sample(11,44,66,LongName);
        var b=new Sample(12,44,66,"Z");
        Verify(a);
        byte[] dirty=mimicBeamSendSlots[0].packets.Get(1116);
        Check(dirty[73]=='X', "long name setup");
        for (int i=94;i<104;i++) dirty[i]=255;
        Verify(b);
        Check(ReferenceEquals(dirty,mimicBeamSendSlots[0].packets.Get(1116)), "expected packet reuse");
        for (int i=51;i<74;i++) Check(dirty[i]==0,"name padding");
        for (int i=94;i<104;i++) Check(dirty[i]==0,"reserved bytes");
        Verify(new Sample(12,0,0,null));
        Verify(new Sample(13,48,69,null));
        Verify(new Sample(14,92,6,"V"));
        Verify(new Sample(15,4,135,"I"));
        Verify(new Sample(16,1024,1536,"Max"));
        var outer=new Sample(21,88,132,"Outer");
        var mid=new Sample(22,88,132,"Middle");
        var inner=new Sample(23,88,132,"Inner");
        int n=packets, v=Validations, c=Counts;
        onBorrow=delegate {
            float now=Time.unscaledTime;
            onBorrow=delegate { Drive(inner); };
            Drive(mid);
            Time.unscaledTime=now;
        };
        Drive(outer);
        Check(packets-n==6 && Validations-v==3 && Counts-c==3,"nested send counts");
        foreach (var slot in mimicBeamSendSlots)
            Check(!slot.busy && slot.visible.SortingLayerName==null,"nested release");
        CaptureMimicBeam(21,actor,null,outer.beam);
        Check(packets-n==6, "unchanged signature throttling");
        outer.beam.filter.transform.position.x=outer.f.X=0.5f;
        outer.f.Sequence=mimicBeamState.mimicBeamSequence+1;
        CaptureMimicBeam(21,actor,null,outer.beam);
        Check(packets-n==8, "signature change sent immediately");
        onBorrow=delegate { throw new ApplicationException(); };
        bool threw=false;
        try { Drive(outer); } catch (ApplicationException) { threw=true; }
        Check(threw && !mimicBeamSendSlots[0].busy, "exception release");
        outer.f.Vertices[0].U=2;
        uint seq=mimicBeamState.mimicBeamSequence;
        Drive(outer);
        Check(mimicBeamState.mimicBeamSequence==seq && !mimicBeamSendSlots[0].busy && mimicBeamState.mimicBeamGeometryRejected==1, "invalid geometry release");
        Check(MimicBeamWire.Encode(outer.f,255,0)==null && MimicBeamWire.FragmentCount(outer.f)==0, "public geometry guard");
        outer.f.Vertices[0].U=0;
        outer.f.Sequence=0;
        Check(MimicBeamWire.Encode(outer.f,255,0)==null,"public sequence guard");
        n=packets;
        var old=mimicBeamSendSlots[0];
        onBorrow=delegate { ClearMimicBeamScratch(); Drive(inner); };
        Drive(outer);
        Check(packets-n==3 && !old.busy && !ReferenceEquals(old,mimicBeamSendSlots[0]), "reset during broadcast");
        ClearMimicBeamScratch();
        foreach (var slot in mimicBeamSendSlots) Check(slot==null,"reset retained a slot");
        mimicBeamState.mimicBeamSequence=uint.MaxValue;
        Verify(outer);
        Check(mimicBeamState.mimicBeamSequence==1,"sequence wrap");
    }

    string Measure(int nv,int ni) {
        const int samples=2000;
        Time.unscaledTime=0f;
        var s=new Sample(31,nv,ni,"Warmed");
        measuring=true;
        for (int i=0;i<200;i++) Drive(s);
        int n=packets, v=Validations, c=Counts;
        long bytes=payload;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<samples;i++) Drive(s);
        long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(packets-n==samples*Chunks(s.f) && Validations-v==samples && Counts-c==samples, "skipped samples/revalidation");
        Check(payload-bytes==samples*(104*Chunks(s.f)+nv*20+ni*2), "wrong byte count");
        Check(allocated==0, "warmed capture + encode + broadcast allocated " + allocated + " B");
        return nv+"v/"+ni+"i: "+samples+" samples, "+(packets-n)+" packets, "+allocated+" B";
    }
    public static string Run() {
        new Probe().Cases();
        return "PASS parity, padding, decode, reentry, reset, validation and cadence. Warm ~20 Hz: "
            +new Probe().Measure(88,132)+"; "+new Probe().Measure(92,135)+"; "+new Probe().Measure(1024,1536);
    }
}
}
'@
$fixture = $fixture.Replace('PROTOCOL_CONSTANTS',$constants).Replace('ENVELOPE_MEMBERS',$envelope).Replace('HOST_MEMBERS',$members)
$source = "namespace WF1 { $projectile } namespace WF1 { $enemyRecovery }" + [Environment]::NewLine + "namespace WF1 { $wire }" + [Environment]::NewLine + $fixture
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0169,0414'
[WF1.EtgMultiplayer.Probe]::Run()
