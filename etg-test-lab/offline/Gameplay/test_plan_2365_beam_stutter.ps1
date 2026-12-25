# Issue 2365. Offline Windows .NET Framework fixture; no game assemblies or build scripts.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
function CheckPath($path) {
    $item = Get-Item -LiteralPath $path -Force
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.LinkType) {
        throw "Unexpected link: $path"
    }
}
CheckPath $root
CheckPath $PSScriptRoot
CheckPath $src
$relay = Join-Path $src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatBeamRelay.cs'
$meshes = Join-Path $src 'Presentation/EtgMultiplayerPlayerMeshes.cs'
$proto = Join-Path $src 'Networking/EtgMultiplayerProtocol.cs'
$packetSlice = Join-Path $src 'Networking/EtgMultiplayerPacketSlice.cs'
CheckPath $packetSlice
CheckPath $relay
CheckPath $meshes
CheckPath $proto
$protocol = [IO.File]::ReadAllText($proto)
if ($protocol -notmatch '(?m)^\s*public const byte Revision\s*=\s*255;' -or
    $protocol -notmatch '(?m)^\s*public const int CompatibilityRevision\s*=\s*415;') {
    throw 'Expected wire 255 / compatibility 415'
}
$mesh = [IO.File]::ReadAllText($meshes)
function Slice([string]$from, [string]$until) {
    $a = $mesh.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing source marker: $from" }
    $b = $mesh.IndexOf($until, $a + $from.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing source boundary: $until" }
    return $mesh.Substring($a, $b - $a)
}
# Keep production methods intact. Truncate only unrelated standard (non-beam) packet branches.
$paths = @(
    Slice 'private readonly CompatBeamVertex[] genericBeamEncodeScratch' '// Batch 2 (#12'
    Slice 'private struct DirtyMeshToken' 'private struct BeamMaterialKey'
    Slice 'private static readonly List<Vector3> uploadMeshVerts' 'private readonly Dictionary<BeamController'
    Slice 'private sealed class PlayerMeshFrame' 'private sealed class LocalPlayerMesh'
    Slice 'private static int[] GetSharedPatternIndices' 'private void ReturnSendQueueBuffers'
    Slice 'private static bool ValidQuadPattern' 'private void DiscoverLocalPlayerMeshesFromRegistry'
    # This fixture exercises the geometry reader, not the separate trail-lifetime caller.
    Slice 'private static bool ReadLocalPlayerMesh' 'private enum LocalMeshRead'
    Slice 'private byte[] BuildPlayerMeshPacket' 'int packetLen = PlayerMeshHeaderSize'
    'throw new Exception("non-beam send"); }'
    Slice 'private void OnGenericBeamDirty' 'private sealed class RemoteTrailScope'
    Slice 'private bool HandlePlayerMesh(byte[] packet' 'if (!IsCompletePlayerMesh(packet))'
    'return false; }'
) -join [Environment]::NewLine
$reset = Slice 'private void ClearPlayerMeshState()' 'localBeamDiffCheckAt = 0f;'
foreach ($call in 'genericBeamReceiver.Clear()', 'dirtyRemoteMeshQueue.Clear()', 'dirtyGenericMeshKeys.Clear()',
                  'genericBeamAtlasCache.Clear()', 'sharedBeamMaterialPool.Clear()', 'localBeamRegistry.Clear()') {
    if (!$reset.Contains($call)) { throw "Missing reset: $call" }
}
if ($paths.Contains('straightExpanded') -or !$paths.Contains('.IngestDecodedHeader(')) { throw 'Lost direct relay path' }
$fixture = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
class CompatPickupWireMap {
    public int ToWirePickupId(int id, bool gun) { return id; }
    public int FromWirePickupId(int id, bool gun) { return -1; }
    public object ShadowGun(int id) { return null; }
}
class BeamTest {
    const int MaxPlayerMeshVertices = 2048, MaxPooledPacketBuffersPerSize = 32, MaxPeers = 8;
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    bool IsClient = true, acceptOwner = true;
    byte mySlot = 1;
    int myFloor, hostFloorCounter, currentEnvelopeBinding;
    CompatPickupWireMap pickupWireMap;
    class PlayerShotOwnerLease {}
    bool HandleBeamImpact(byte[] packet,out PlayerShotOwnerLease lease) { throw new Exception("unexpected impact route"); }
    readonly PlayerShotOwnerLease owner = new PlayerShotOwnerLease();
    bool TryPlayerShotOwner(int slot, int floor, int binding, out PlayerShotOwnerLease lease) {
        lease = acceptOwner ? owner : null;
        return acceptOwner;
    }
    float SampleArrivalTime() { return 1f; }
    readonly Dictionary<int,Stack<byte[]>> meshPacketBufferPool = new Dictionary<int,Stack<byte[]>>();
    readonly Queue<DirtyMeshToken> dirtyRemoteMeshQueue = new Queue<DirtyMeshToken>();
    readonly HashSet<ulong> dirtyGenericMeshKeys = new HashSet<ulong>();
    struct Vector2 { public float x,y; }
    struct Vector3 {
        public float x,y,z;
        public static Vector3 back = new Vector3 { z=-1 };
        public static Vector3 operator -(Vector3 a, Vector3 b) {
            return new Vector3 { x=a.x-b.x, y=a.y-b.y, z=a.z-b.z };
        }
    }
    struct Bounds {}
    struct Color32 { public byte r,g,b,a; }
    class Color { public static Color32 white = new Color32 { r=255,g=255,b=255,a=255 }; }
    class Mathf { public static float Abs(float x) { return Math.Abs(x); } }
    static bool IsFinite(float x) { return CompatBeamMeshCodec.IsFinite(x); }
    class GameObject { public int layer=6; public bool activeInHierarchy=true; }
    class Projectile {}
    class Shader {
        public int reads;
        public string name { get { reads++; return "Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive"; } }
    }
    class Material {
        public Shader shader = new Shader();
        public bool HasProperty(string key) { return key=="_TintColor" || key=="_EmissivePower"; }
        public float GetFloat(string key) { return 2.5f; }
        public Color32 GetColor(string key) { return new Color32 {r=23,g=40,b=18,a=199}; }
    }
    class Renderer {
        public bool enabled=true;
        public string sortingLayerName="Player";
        public int sortingOrder=-12;
        public Material sharedMaterial = new Material();
    }
    class tk2dBaseSprite {
        public int spriteId=37, renderReads, colorReads;
        public Renderer rend = new Renderer();
        public Renderer renderer { get { renderReads++; return rend; } }
        public Color32 color { get { colorReads++; return Color.white; } }
        public GameObject gameObject = new GameObject();
    }
    class Transform {
        public Vector3 position = new Vector3 {x=10,y=5,z=3};
        public Vector3 TransformPoint(Vector3 p) {
            return new Vector3 { x=position.x+2*p.x, y=position.y+p.y, z=position.z+p.z };
        }
    }
    class MeshFilter {
        public GameObject gameObject = new GameObject();
        public Mesh sharedMesh = new Mesh();
        public int reads;
        Transform tr = new Transform();
        public Transform transform { get { reads++; return tr; } }
    }
    class Mesh {
        public int vertexCount=8, subMeshCount=1, clears, triangles, writes;
        public Bounds bounds;
        public bool colored;
        public float u=.125f;
        int[] pattern = {0,1,2,2,1,3,0,0,0,0,0,0};
        public void GetTriangles(List<int> list,int channel) {
            list.Clear(); for (int i=0;i<pattern.Length;i++) list.Add(pattern[i]);
        }
        public void GetVertices(List<Vector3> list) {
            list.Clear();
            for(int i=0;i<8;i++) list.Add(new Vector3 {x=(i&1)*1.113f,y=(i&2)*.217f,z=.5f});
        }
        public void GetUVs(int channel,List<Vector2> list) {
            list.Clear();
            for(int i=0;i<8;i++) list.Add(new Vector2 {x=(i&1)==0?u:.75f,y=(i&2)*.5f});
        }
        public void GetColors(List<Color32> list) {
            list.Clear(); if(colored) for(int i=0;i<8;i++) list.Add(new Color32 {r=(byte)i});
        }
        public void Clear(bool keep) { clears++; vertexCount=0; }
        public void SetVertices(List<Vector3> v) { vertexCount=v.Count; writes++; }
        public void SetUVs(int channel,List<Vector2> uv) {}
        public void SetColors(List<Color32> c) {}
        public void SetNormals(List<Vector3> n) {}
        public void SetTriangles(List<int> i,int channel,bool recalc) { triangles++; }
    }
    class NetworkProjectile {
        public Vector3 position;
        public byte kind=3;
        public ushort spriteId, template=65535;
        public uint id=7, sequence;
    }
    class PlayerTrailSource { public bool particleOnly; }
    class LocalPlayerMesh {
        public PlayerTrailSource trail;
        public tk2dBaseSprite sprite=new tk2dBaseSprite();
        public PlayerMeshFrame frame=new PlayerMeshFrame();
    }
    bool compact;
    bool IsEligibleStraightBeamModel(LocalPlayerMesh local) { return compact; }
    // Stand in only for the Unity visual object boundary; upload and topology caching are production.
    readonly Mesh display = new Mesh {vertexCount=0};
    int destroys, creates;
    class UnityGenericBeamRenderSink : ICompatBeamRenderSink {
        readonly BeamTest p;
        int count, pattern=-1;
        public UnityGenericBeamRenderSink(BeamTest plugin) { p=plugin; }
        public object Apply(object existing, CompatBeamMeshFrame f) {
            if (existing==null) p.creates++;
            uploadMeshVerts.Clear(); uploadMeshUvs.Clear(); uploadMeshColors.Clear();
            for(int i=0;i<f.VertexCount;i++) {
                CompatBeamVertex v=f.Vertices[i];
                uploadMeshVerts.Add(new Vector3{x=v.X,y=v.Y,z=v.Z});
                uploadMeshUvs.Add(new Vector2{x=v.U,y=v.V});
                uploadMeshColors.Add(new Color32{r=v.R,g=v.G,b=v.B,a=v.A});
            }
            UploadMeshZeroGc(p.display,uploadMeshVerts,uploadMeshUvs,uploadMeshColors,
                f.Header.Pattern,ref count,ref pattern,new Bounds());
            return p.display;
        }
        public void Destroy(object handle) { Check(handle==p.display,"foreign handle"); p.destroys++; }
    }
    /*PATHS*/
    static void Check(bool ok,string reason) { if (!ok) throw new Exception(reason); }
    readonly LocalPlayerMesh local=new LocalPlayerMesh();
    readonly MeshFilter filter=new MeshFilter();
    byte[] lastStraight, lastGeneric;
    bool Receive(byte[] packet) {
        PlayerShotOwnerLease lease;
        return HandlePlayerMesh(packet,out lease);
    }
    void Flush() {
        Check(dirtyRemoteMeshQueue.Count==1,"dirty coalescing");
        DirtyMeshToken token=dirtyRemoteMeshQueue.Dequeue();
        Check(token.IsGeneric && dirtyGenericMeshKeys.Remove(token.Key)
            && genericBeamReceiver.ApplyDirty(token.Key,token.Generation),"dirty upload");
    }
    CompatBeamMeshFrame Active() {
        CompatBeamMeshFrame f;
        Check(genericBeamReceiver.TryGetActiveFrame(1,7,out f),"missing frame");
        return f;
    }
    void Send(bool straight) {
        Check(ReadLocalPlayerMesh(filter,local),"capture");
        compact=straight;
        local.frame.shot.sequence++;
        byte[] b=BuildPlayerMeshPacket(local.frame,0,4,local);
        Check(b!=null && b.Length==(straight ? 80 : 120) && b[20]==(straight ? 4 : 3),"encoding");
        byte[] old=straight?lastStraight:lastGeneric;
        Check(old==null || old==b,"packet pool miss");
        if(straight) lastStraight=b; else lastGeneric=b;
        mySlot=0;
        Check(Receive(b),"packet rejected");
        mySlot=1;
        ReturnPacketBuffer(b);
    }
    void Hot(int n) {
        for(int i=0;i<n;i++) { Send((i&1)==0); Flush(); }
    }
    void Run() {
        Send(false); Send(true); Flush();
        CompatBeamMeshFrame f=Active();
        CompatBeamVertex[] verts=f.Vertices;
        Check(f.VertexCount==4 && f.Header.Slot==1 && f.Header.Kind==3 && f.Header.Sequence==2
            && f.Header.Revision==255 && f.Header.Flags==11 && f.Header.Shader==2
            && f.Header.Emission==2.5f && f.Header.TintR==23 && f.Header.TintA==199
            && f.Header.SpriteId==37 && f.Header.Layer==6 && f.Header.SortingOrder==-12
            && f.Header.Pattern==local.frame.pattern && f.Header.PosX==10 && f.Header.PosZ==3.5f,"header");
        // Legacy compact -> generic expansion rounded reconstructed offsets to 1/64.
        Check(verts!=straightQuad && verts[0].Y==-14f/64 && verts[2].Y==14f/64
            && verts[1].X==142f/64 && verts[1].U==49151f/65535 && verts[3].V==1
            && verts[0].R==255 && verts[0].A==255,"winding, quantization or tint");
        straightQuad[1].X=12;
        Check(verts[1].X==142f/64,"escaped straight scratch");
        Check(!Receive(lastStraight),"loopback");
        mySlot=0;
        Check(Receive(lastStraight) && Receive(lastGeneric) && playerMeshFramesReceived==2
            && dirtyRemoteMeshQueue.Count==0,"duplicate or stale commit");
        byte[] invalid=(byte[])lastGeneric.Clone();
        invalid[12]=3; invalid[64]=0; invalid[65]=128;
        Check(!Receive(invalid) && f.Header.Sequence==2,"invalid offset");
        invalid=(byte[])lastStraight.Clone();
        invalid[12]=3; invalid[79]=0;
        Check(!Receive(invalid) && f.Header.Sequence==2,"invalid corners");
        acceptOwner=false;
        Check(!Receive(lastStraight),"missing owner");
        acceptOwner=true; mySlot=1;
        Console.WriteLine("PASS wire 255/415: straight/generic parity, ownership, stale and malformed input");
        Hot(256);
        PlayerMeshFrame frame=local.frame;
        Vector3[] v=frame.vertices; Vector2[] uv=frame.uv; Color32[] c=frame.colors;
        int[] idx=GetSharedPatternIndices(frame.pattern,4);
        int reads=filter.reads, writes=display.writes, triangles=display.triangles;
        int shaders=local.sprite.rend.sharedMaterial.shader.reads;
        long committed=playerMeshFramesReceived;
        var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        Func<long> bytes=method==null ? null : (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
        if(bytes!=null) bytes();
        const int N=8192;
        GC.Collect();
        int gen0=GC.CollectionCount(0);
        long before=bytes==null ? 0 : bytes();
        Hot(N);
        long delta=bytes==null ? 0 : bytes()-before;
        int collections=GC.CollectionCount(0)-gen0;
        Check(collections==0 && delta==0,"hot allocation: "+delta+" bytes, gen0="+collections);
        Check(playerMeshFramesReceived==committed+N && display.writes==writes+N
            && display.triangles==triangles && triangles==1 && display.clears==1
            && GetSharedPatternIndices(frame.pattern,4)==idx && creates==1,"topology cache");
        Check(filter.reads==reads+N && local.sprite.renderReads==reads+N && local.sprite.colorReads==reads+N
            && local.sprite.rend.sharedMaterial.shader.reads==shaders+N,"component reads");
        Check(v==frame.vertices && uv==frame.uv && c==frame.colors && f==Active() && verts==f.Vertices
            && genericBeamReceiver.PendingBytesTotal==0 && genericBeamReceiver.ActiveCount==1,"buffer reuse");
        Console.WriteLine("PASS 8192 warm frames: "+(bytes==null?"allocation counter unavailable":delta+" B")
            +", gen0="+collections+", capture/packet/frame/topology cache hits");
        filter.sharedMesh.colored=true;
        Check(ReadLocalPlayerMesh(filter,local) && frame.colors[3].r==3 && frame.vertexCount==4,"mesh colors");
        filter.sharedMesh.u=float.NaN;
        Check(!ReadLocalPlayerMesh(filter,local),"bad UV");
        CompatBeamMeshReceiver r=genericBeamReceiver;
        CompatBeamMeshHeader h=f.Header;
        h.Sequence++;
        CompatBeamVertex[] multi=new CompatBeamVertex[76];
        multi[75].R=77;
        byte[] head=Chunk(h,multi,0,72), tail=Chunk(h,multi,72,4);
        mySlot=0;
        Check(Receive(tail) && Receive(tail) && r.PendingCount==1 && r.PendingBytesTotal==76*24,"partial");
        Check(Receive(head) && r.PendingBytesTotal==0 && Active().VertexCount==76
            && Active().Vertices[75].R==77,"out-of-order reassembly");
        Flush();
        h.Sequence++; Check(Receive(Chunk(h,multi,0,72)),"pending");
        h.Sequence++; Check(Receive(Chunk(h,multi,0,72)) && r.SupersededCount==1,"superseded");
        r.Clear(); r.Clear();
        Check(r.ActiveCount==0 && r.PendingCount==0 && r.SupersededCount==0 && r.PendingBytesTotal==0
            && destroys==1 && f.Vertices==null,"clear");
        Check(Receive(lastStraight),"restart"); Flush();
        r.EndBeam(1,7); r.EndBeam(1,7);
        Check(destroys==2 && Receive(lastStraight) && r.ActiveCount==0,"end");
        r.RetireSlot(1);
        Check(Receive(lastGeneric),"slot reuse"); Flush();
        Check(Receive(head),"partial after restart");
        r.Tick(3f);
        Check(destroys==3 && r.ActiveCount==0 && r.PendingBytesTotal==0,"expiry");
        Console.WriteLine("PASS reassembly, supersession, clear, end, slot reuse and expiry");
    }
    static byte[] Chunk(CompatBeamMeshHeader h, CompatBeamVertex[] v, int start,int count) {
        byte[] b=new byte[CompatBeamMeshCodec.PacketLength(count)];
        int written;
        Check(CompatBeamMeshCodec.TryEncodeChunk(Magic,ProtocolRevision,h,v,v.Length,start,count,MaxPeers,b,out written)
            && written==b.Length,"chunk");
        return b;
    }
    static int Main() {
        try { new BeamTest().Run(); return 0; }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
}
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw '.NET Framework C# 5 compiler required' }
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('beam2365_' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $scratch 'Beam2365.cs'
$exe = Join-Path $scratch 'Beam2365.exe'
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
New-Item -Path $scratch -ItemType Directory | Out-Null
CheckPath $scratch
try {
    $env:TEMP = $scratch
    $env:TMP = $scratch
    [IO.File]::WriteAllText($source, $fixture.Replace('/*PATHS*/',$paths), [Text.Encoding]::UTF8)
    & $csc /nologo /noconfig /langversion:5 /optimize+ /nowarn:0649,0169,0414 /r:System.dll /r:System.Core.dll "/out:$exe" $source $relay $packetSlice
    if ($LASTEXITCODE -ne 0) { throw 'Beam regression compilation failed' }
    CheckPath $exe
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Beam regression failed' }
}
finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    CheckPath $scratch
    foreach ($file in $source,$exe) {
        if (Test-Path -LiteralPath $file) { CheckPath $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($scratch,$false)
}
