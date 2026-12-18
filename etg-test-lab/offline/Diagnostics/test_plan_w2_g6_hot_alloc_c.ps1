# Offline C#5 encoder harness. Dependencies are deterministic fixtures, not live game state.
$ErrorActionPreference='Stop'
$sourceDir = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
$d,$m,$t=@('Delivery','Messages','TransportWire') | ForEach-Object {
    Get-Content -Raw -LiteralPath (Resolve-CurrentSource "EtgMultiplayerProjectileReflection$_.cs")
}
function Section($src,$begin,$end) {
    $a=$src.IndexOf($begin)
    $b=$src.IndexOf($end,$a)
    if($a -lt 0 -or $b -lt $a){ throw "Missing $begin" }
    $src.Substring($a,$b-$a)
}
$part0=$(Section $d 'public sealed class ProjectileReflectionDeliveryRoute' '        internal sealed class Frame')
$part1=$(Section $d 'internal static void WriteParticipant' '        internal static ProjectileReflectionParticipant ReadParticipant(BinaryReader')
$part2=$(Section $d 'internal static byte[] Encode(' '        internal static bool TryRead(')
$part3=$(Section $t 'internal static class ProjectileReflectionTransportWire' '        internal sealed class Frame')
$part4=$(Section $t 'private static bool Generation' '        internal static bool Validate(')
$part5=$(Section $m 'public enum ProjectileReflectionMessageKind' '        public ProjectileReflectionGrant Grant()')
$part6=$(Section $m 'public static class ProjectileReflectionMessageCodec' '        private static bool EmptyParticipant')
$part7=$(Section $m 'public static byte[] Encode(' '        public static bool TryRead(')
$part8=$(Section $m 'private static byte[] EncodeLeaseLookup' '        private static bool ValidLeaseRoute')
$part9=$(Section $m 'private static byte[] EncodeSnapshot' '        private static bool TryReadSnapshot')
$source=@"
namespace Current {
using System;
using System.IO;
public static class WireProtocol { public const byte Revision=255; public const uint Magic=1234; public const int MaxInnerPayload=4096; }
public struct ProjectileReflectionParticipant { public byte Slot; public Guid Incarnation; public uint ConnectionGeneration; public bool IsValid { get { return true; } } }
public struct ProjectileReflectionLease { public Guid WireSession,Branch,AuthorityIncarnation; public ushort Floor; public uint ProjectileId; public ulong Version; public bool IsValid { get { return true; } } }
public class ProjectileReflectionRequest { public ProjectileReflectionLease ExpectedLease; public ProjectileReflectionParticipant Requester; public ulong DeliverySequence; public uint PayloadHash; public ProjectileReflectionRequest Key { get {return this;} } public ulong TxnId; }
public class ProjectileReflectionReplicaState { public byte[] StateBytes; public ProjectileReflectionLease Lease; public ProjectileReflectionParticipant Holder; public uint WorldSequence; public uint StateHash; }
public static class TxnState { public const byte Executed=4; }
public static class ProjectileReflectionObservationCodec { public const int InvocationSize=32; public static uint Hash(byte[] p) {return 42;} }
$part0
public struct RouteFields { public ProjectileReflectionParticipant Local; }
internal static bool TryReadHeader(byte[] p,int i,int n,out RouteFields route,out ulong seq,out uint hash) {route=new RouteFields();seq=1;hash=42;return true;}
$part1
$part2
}
$part3
$part4
}
$part5
}
$part6
$part7
$part8
$part9
}
public static class Bench {
    static Guid id=new Guid("01234567-89ab-cdef-0123-456789abcdef");
    static ProjectileReflectionParticipant a=new ProjectileReflectionParticipant { Incarnation=id, ConnectionGeneration=33 };
    static ProjectileReflectionParticipant b=new ProjectileReflectionParticipant { Incarnation=id, Slot=1, ConnectionGeneration=34 };
    static ProjectileReflectionDeliveryRoute r=new ProjectileReflectionDeliveryRoute(id,id,id,1,id,a,b);
    static ProjectileReflectionLease l=new ProjectileReflectionLease { WireSession=id,Branch=id,AuthorityIncarnation=id,Floor=1,ProjectileId=7,Version=8 };
    static byte[] bytes=new byte[513];
    static ProjectileReflectionMessage msg,query,reply,snap;
    static Bench() {
        for(int i=0;i<bytes.Length;i++) bytes[i]=(byte)(i+17);
        msg=new ProjectileReflectionMessage(ProjectileReflectionMessageKind.Result,new ProjectileReflectionRequest {ExpectedLease=l,Requester=b,DeliverySequence=3,PayloadHash=5,TxnId=9},a,1,2,4,new byte[32],bytes);
        query=new ProjectileReflectionMessage(ProjectileReflectionMessageKind.LeaseQuery,new ProjectileReflectionLeaseLookup(7,8,ProjectileReflectionLeaseStatus.Query,l,b));
        reply=new ProjectileReflectionMessage(ProjectileReflectionMessageKind.LeaseReply,new ProjectileReflectionLeaseLookup(7,8,ProjectileReflectionLeaseStatus.Available,l,b));
        snap=new ProjectileReflectionMessage(new ProjectileReflectionReplicaState {Lease=l,Holder=b,StateBytes=bytes,WorldSequence=1,StateHash=42});
    }
    public static byte[] Run(int n) {
        switch(n) {
        case 0:return ProjectileReflectionDeliveryWire.Encode(r,1,2,42,bytes);
        case 1:return ProjectileReflectionDeliveryWire.Encode(r,2,2,42,null);
        case 2:return ProjectileReflectionMessageCodec.Encode(msg);
        case 3:return ProjectileReflectionMessageCodec.Encode(query);
        case 4:return ProjectileReflectionMessageCodec.Encode(reply);
        case 5:return ProjectileReflectionMessageCodec.Encode(snap);
        case 6:return ProjectileReflectionTransportWire.EncodeHello(1,2,id,3,4);
        case 7:return ProjectileReflectionTransportWire.EncodeOffer(2,3,id,4,r);
        case 8:return ProjectileReflectionTransportWire.EncodeOffer(3,3,id,4,r);
        default:return ProjectileReflectionTransportWire.WrapDelivery(bytes);
        }
    }
    public static long Measure(int n) {
        for(int i=0;i<200;i++)Run(n);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<5000;i++)Run(n);
        return (GC.GetAllocatedBytesForCurrentThread()-start)/5000;
    }
}
}
"@
# Restore legacy copy-out and defensive getter reads for an in-process A/B comparison.
$old=$source.Replace('namespace Current','namespace Legacy')
$old=$old -replace '(?s)byte\[\] encoded = new byte\[HeaderSize \+ packet.Length\];\s+encoded\[0\].*?return encoded;', @'
            using (MemoryStream stream = new MemoryStream(HeaderSize + packet.Length))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                Header(writer, Delivery, route.Local.Slot);
                writer.Write(packet);
                return stream.ToArray();
            }
'@
$old=$old -replace 'byte\[\] encoded = new byte\[([^\]]+)\];\s+using \(MemoryStream stream = new MemoryStream\(encoded\)\)','using (MemoryStream stream = new MemoryStream($1))'
$old=$old.Replace('return encoded;', 'return stream.ToArray();').Replace('ProjectileReflectionRequest request = message.Request;', 'byte[] inv=message.Invocation, st=message.StateBytes; ProjectileReflectionRequest request = message.Request;').Replace('message.PayloadSize','inv.Length + st.Length').Replace('message.WritePayload(encoded, (int)stream.Position);','writer.Write((ushort)inv.Length); writer.Write((ushort)st.Length); writer.Write(inv); writer.Write(st);')
Add-Type -TypeDefinition ($source+$old) -CompilerOptions '/langversion:5'
$before=$after=0
foreach($i in 0..9){
    $ref=[Legacy.Bench]::Run($i)
    $packet=[Current.Bench]::Run($i)
    if(!$packet -or [Convert]::ToBase64String($ref) -cne [Convert]::ToBase64String($packet)){ throw "Wire mismatch $i" }
    $packet[0]=255
    if([Convert]::ToBase64String($ref) -cne [Convert]::ToBase64String([Current.Bench]::Run($i))){ throw "Aliasing $i" }
    $x=[Legacy.Bench]::Measure($i)
    $y=[Current.Bench]::Measure($i)
    if($y -ge $x){throw "Allocation regression $i"}
    $before+=$x; $after+=$y
    "PASS case $i bytes/op $x -> $y"
}
"PASS 10/10 bytes per ten encodes $before -> $after"
