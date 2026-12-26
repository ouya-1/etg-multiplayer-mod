$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '..')
function Extract($source, $pattern) {
    $match = [regex]::Match($source, $pattern, 'Singleline,Multiline')
    if (!$match.Success) { throw "Missing encoder: $pattern" }
    $match.Value
}
function Variant($label) {
    $helpers = $phaseContract = ''
    foreach ($name in 'EnemyExplosionWire','CheckpointTransfer','Spectres','GunSoulRecovery') {
        $file = "src/EtgMultiplayer$name.cs"
        if ($label -eq 'Before') {
            $source = (git show "232b292c:$file") -join "`n"
            if ($LASTEXITCODE) { throw "git show $file failed" }
        } else {
            $source = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $file)
            if ($source.Contains('BitConverter.GetBytes(')) { throw $file }
            $writer = $name
            if ($name -eq 'GunSoulRecovery') {
                if (!$source.Contains('bonfireRecovery.RestoreNotification(saved);')) {throw 'bonfire restore dispatch'}
                $source = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerGunSoulReset.cs')
                $writer = 'GunSoulReset'
                if ($source.Contains('BitConverter.GetBytes(') -or $source -notmatch 'localBonfireSequence = saved\.bonfireSequence;\s*pendingGunSoulBonfire = null;\s*if \(saved\.bonfirePending\) QueueNotification\(saved\.pendingBonfireRoom\);') {throw 'bonfire wire input'}
            }
            $writerType = Extract $source "\[StructLayout\(LayoutKind\.Explicit\)\]\s+private struct ${writer}Bytes.*?^        \}"
            if ($name -notin 'CheckpointTransfer','Spectres') { $helpers += $writerType }
        }
        switch ($name) {
            EnemyExplosionWire { $enemy = Extract $source 'public const byte Message.*?(?=public static bool TryRead)' }
            CheckpointTransfer {
                $access = if ($label -eq 'Before') { 'private' } else { 'internal' }
                $members = @(
                    Extract $source "$access const byte MsgCheckpoint = [^;]+;"
                    Extract $source "$access const byte CheckpointPrepare = [^;]+;"
                    Extract $source 'private const int CheckpointHeaderSize = [^;]+;'
                    Extract $source "$access static byte\[\] BuildCheckpointPacket\(.*?^        \}"
                ) -join [Environment]::NewLine
                if ($label -eq 'Before') {
                    $checkpoint = $members
                } else {
                    if ($source -notmatch 'internal static class CheckpointTransferFlow\b') { throw 'checkpoint owner' }
                    $hostSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerRoomAdmission.cs')
                    $forward = Extract $hostSource 'private static byte\[\] BuildCheckpointPacket\(.*?^        \}'
                    if ($forward -notmatch 'return CheckpointTransferFlow\.BuildCheckpointPacket\(') { throw 'checkpoint forwarder' }
                    $identity = Extract $source '\[StructLayout\(LayoutKind\.Explicit\)\]\s+private struct CheckpointIdentity.*?^        \}'
                    $checkpoint = "static class CheckpointTransferFlow { $writerType $identity $members } $forward"
                }
            }
            Spectres {
                if ($label -eq 'Before') {
                    $spectreMembers = Extract $source 'private const byte MsgSpectrePhase = [^;]+;'
                    $body = Extract $source 'byte\[\] pkt = new byte\[PacketSize\];.*?(?=BroadcastWorldPacket\(pkt\))'
                    $spectre = "$body return pkt;"
                } else {
                    $hostSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerNativeEnemyPlacement.cs')
                    if ($source -notmatch 'internal static class SpectrePhaseFlow\b' -or
                        $source -notmatch 'using PhaseWire = EtgMultiplayer\.EtgMultiplayerPlugin\.PacketValidationValues;' -or
                        $source -notmatch 'port\.Publish\(BuildSpectrePhase\(kv\.Key, entry\)\);' -or
                        $hostSource -notmatch 'SpectrePhaseFlow\.TickHost\(new SpectreHostPort\(this\),' -or
                        $hostSource -notmatch 'public void Publish\(byte\[\] packet\)\s*\{\s*owner\.BroadcastWorldPacket\(packet\);\s*\}') {
                        throw 'spectre host encoder dispatch'
                    }
                    $protocolSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerActiveEffectFeedback.cs')
                    $values = Extract $protocolSource 'internal static class PacketValidationValues\b.*?^        \}'
                    $fields = foreach ($field in 'uint Magic','byte ProtocolRevision','int PacketSize') {
                        Extract $values "internal const $field = [^;]+;"
                    }
                    $phaseContract = "internal static class PacketValidationValues { $($fields -join [Environment]::NewLine) }"
                    $record = Extract $source 'internal sealed class SpectrePhaseBroadcast\b.*?^        \}'
                    $message = Extract $source 'internal const byte MsgSpectrePhase = [^;]+;'
                    $encoder = Extract $source 'private static byte\[\] BuildSpectrePhase\(.*?^        \}'
                    # The native ledger owns the record; don't charge an invented record allocation to the encoder.
                    $spectreMembers = @"
static class SpectrePhaseFlow {
    $writerType $record $message $encoder
    static readonly SpectrePhaseBroadcast current = new SpectrePhaseBroadcast();
    internal static byte[] Probe(int id,byte phase,byte count,float angle,uint revision) {
        current.phase=phase; current.count=count; current.angle=angle; current.revision=revision;
        return BuildSpectrePhase(id,current);
    }
}
"@
                    $spectre = 'return SpectrePhaseFlow.Probe(id,entry.phase,entry.count,entry.angle,entry.revision);'
                }
            }
            GunSoulRecovery { $bonfire = Extract $source 'byte\[\] packet = new byte\[16\];.*?(?=pendingGunSoulBonfire = packet;)' }
        }
    }
    # Fixture-only stand-ins for dependencies outside these four sources.
    @"
static class $label {
    $helpers
    const uint Magic = 0xAABBCCDD;
    static class WireProtocol { public const uint Magic = $label.Magic; public const byte Revision = $label.ProtocolRevision; }
    const byte ProtocolRevision=255;
    const int PacketSize=100;
    $phaseContract
    static class CheckpointDeflate { public const int ChunkBytes=32, HeaderBytes=104, CompressedHeaderBytes=108; }
    static class GunSoulResetWire { public const byte BonfireMessage=23; }
    internal class CheckpointSender { public byte[] bytes=new byte[35], digest=new byte[32]; public int rawLength; }
    struct Entry { public byte phase,count; public float angle; public uint revision; }
    struct Room { public int x,y; }
    struct Saved { public Room pendingBonfireRoom; public uint bonfireSequence; }
    $enemy
    $checkpoint
    $spectreMembers
    static readonly Guid token=new Guid("01234567-89ab-cdef-0123-456789abcdef");
    static readonly Frame frame=new Frame { Kind=Blast, Enemy=token, Sequence=uint.MaxValue, Component=255,
        RoomX=-65536, RoomY=65536, CreatedMs=uint.MaxValue, SentMs=1, PhaseSeconds=float.MaxValue, Angle=-360 };
    static readonly CheckpointSender sender=new CheckpointSender();
    public static byte[] Run(int path,int n,float value) {
        if(path==0) {
            frame.X=value;
            return Encode(frame,255);
        }
        if(path==1) {
            sender.rawLength=n<0?int.MaxValue:0;
            sender.bytes[32]=123; sender.digest[31]=201;
            return BuildCheckpointPacket(1,255,uint.MaxValue,n,token,Guid.Empty,token,n==0?null:sender,n<0?32:0,9);
        }
        if(path==2) {
            int id=n;
            Entry entry=new Entry { phase=1,count=255,angle=value,revision=unchecked((uint)n) };
            $spectre
        }
        Saved saved=new Saved { pendingBonfireRoom=new Room { x=n,y=~n },bonfireSequence=unchecked((uint)n) };
        $(if ($label -eq 'After') {'uint localBonfireSequence=saved.bonfireSequence; Room room=saved.pendingBonfireRoom;'})
        $bonfire
        return packet;
    }
}
"@
}
$cs = @"
#pragma warning disable 0649
using System;
using System.Runtime.InteropServices;
using EtgMultiplayerPlugin = After;
using PhaseWire = After.PacketValidationValues;
$(Variant Before)
$(Variant After)
public static class WaveThree {
    delegate byte[] Encoder(int path,int n,float value);
    static long Measure(Encoder encode,int path) {
        for(int i=0;i<512;i++) encode(path,-1,-123.5f);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<4096;i++) encode(path,-1,-123.5f);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Test() {
        string[] names={"EnemyExplosionWire","CheckpointTransfer","Spectres","GunSoulRecovery"};
        float[] floats={0f,-0f,float.NaN,BitConverter.ToSingle(new byte[]{1,2,192,127},0),
            float.PositiveInfinity,float.NegativeInfinity,float.Epsilon,-65536f,65536f,65537f,-17.25f};
        for(int p=0;p<4;p++) {
            foreach(int n in new int[]{int.MinValue,-32768,-1,0,1,32767,65535,int.MaxValue})
            foreach(float f in floats) {
                byte[] a=Before.Run(p,n,f), b=After.Run(p,n,f);
                if(a==null && b==null && p==0) continue;
                if(a==null || b==null || a.Length!=b.Length) throw new Exception(names[p]+" length");
                byte[] c=After.Run(p,n,f);
                if(Object.ReferenceEquals(b,c)) throw new Exception("shared packet");
                for(int j=0;j<a.Length;j++) {
                    if(a[j]!=b[j] || a[j]!=c[j]) throw new Exception(names[p]+" byte "+j);
                    b[j]^=255;
                    if(c[j]!=a[j]) throw new Exception("alias");
                }
            }
            long oldBytes=Measure(Before.Run,p), newBytes=Measure(After.Run,p);
            Console.WriteLine("{0} 4096 calls: {1} -> {2} B",names[p],oldBytes,newBytes);
            if(newBytes>=oldBytes) throw new Exception(names[p]+" allocation");
        }
    }
}
"@
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5'
[WaveThree]::Test()
